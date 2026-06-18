#include "FlowRunnerManager.h"
#include "FlowRunner.h"
#include "FlowNodeTypes.h"
#include "VisionClient/VisionClient.h"
#include "VisionClient/VisionClientManager.h"

#include <QMetaObject>

using PreservedNodeOutputs = QHash<QString, QJsonObject>;

namespace {

bool queryRunnerRunning(FlowRunner *runner)
{
    if (!runner)
        return false;
    bool running = false;
    QMetaObject::invokeMethod(runner, "isRunning", Qt::BlockingQueuedConnection,
                              Q_RETURN_ARG(bool, running));
    return running;
}

} // namespace

FlowRunnerManager *FlowRunnerManager::instance()
{
    static FlowRunnerManager s_instance;
    return &s_instance;
}

FlowRunnerManager::FlowRunnerManager(QObject *parent)
    : QObject(parent)
{
    qRegisterMetaType<FlowNodeType>("FlowNodeType");
    qRegisterMetaType<PreservedNodeOutputs>("PreservedNodeOutputs");
}

FlowRunner *FlowRunnerManager::ensureRunner(const QString &flowId)
{
    QMutexLocker lock(&m_mutex);
    RunnerContext &ctx = m_runners[flowId];
    if (ctx.runner)
        return ctx.runner;

    ctx.thread = new QThread(this);
    ctx.thread->setObjectName(QStringLiteral("FlowThread-%1").arg(flowId.left(8)));
    ctx.runner = new FlowRunner();
    ctx.runner->moveToThread(ctx.thread);

    wireRunner(ctx.runner, flowId);

    connect(VisionClientManager::instance(), &VisionClientManager::clientResponseReceived,
            ctx.runner, &FlowRunner::onVisionResponse, Qt::QueuedConnection);

    ctx.thread->start();
    return ctx.runner;
}

void FlowRunnerManager::wireRunner(FlowRunner *runner, const QString &flowId)
{
    connect(runner, &FlowRunner::logMessage, this,
            [this](const QString &message, const QString &type) {
                emit logMessage(message, type);
            });
    connect(runner, &FlowRunner::flowStarted, this,
            [this, flowId](const QString &startedFlowId, const QString &flowName) {
                const QString id = startedFlowId.isEmpty() ? flowId : startedFlowId;
                emit flowStarted(id, flowName);
            });
    connect(runner, &FlowRunner::flowFinished, this,
            [this, flowId](const QString &finishedFlowId, bool success) {
                const QString id = finishedFlowId.isEmpty() ? flowId : finishedFlowId;
                emit flowFinished(id, success);
            });
    connect(runner, &FlowRunner::nodeStarted, this,
            [this, flowId](const QString &nodeId, const QString &nodeTitle) {
                emit nodeStarted(flowId, nodeId, nodeTitle);
            });
    connect(runner, &FlowRunner::nodeFinished, this,
            [this, flowId](const QString &nodeId, bool success, qint64 durationMs) {
                emit nodeFinished(flowId, nodeId, success, durationMs);
            });
    connect(runner, &FlowRunner::displayImageAt, this, &FlowRunnerManager::displayImageAt);
}

bool FlowRunnerManager::isFlowRunning(const QString &flowId) const
{
    if (flowId.isEmpty())
        return false;

    QMutexLocker lock(&m_mutex);
    return queryRunnerRunning(m_runners.value(flowId).runner);
}

bool FlowRunnerManager::isAnyRunning() const
{
    QMutexLocker lock(&m_mutex);
    for (auto it = m_runners.constBegin(); it != m_runners.constEnd(); ++it) {
        if (queryRunnerRunning(it.value().runner))
            return true;
    }
    return false;
}

FlowRunner *FlowRunnerManager::runnerForFlow(const QString &flowId) const
{
    QMutexLocker lock(&m_mutex);
    return m_runners.value(flowId).runner;
}

void FlowRunnerManager::runFlow(const QString &flowId, const QString &flowName)
{
    if (flowId.isEmpty())
        return;

    FlowRunner *runner = ensureRunner(flowId);
    if (queryRunnerRunning(runner)) {
        emit logMessage(QStringLiteral("流程正在运行，忽略新的触发请求"), QStringLiteral("WARNING"));
        return;
    }

    QMetaObject::invokeMethod(runner, "runFlow", Qt::QueuedConnection,
                              Q_ARG(QString, flowId), Q_ARG(QString, flowName));
}

void FlowRunnerManager::runFlowFromData(const QString &flowId, const QString &flowName, const QByteArray &data,
                                        const QString &preferredStartNodeId)
{
    if (flowId.isEmpty())
        return;

    FlowRunner *runner = ensureRunner(flowId);
    if (queryRunnerRunning(runner)) {
        emit logMessage(QStringLiteral("流程正在运行，忽略新的运行请求"), QStringLiteral("WARNING"));
        return;
    }

    QMetaObject::invokeMethod(runner, "runFlowFromData", Qt::QueuedConnection,
                              Q_ARG(QString, flowId), Q_ARG(QString, flowName), Q_ARG(QByteArray, data),
                              Q_ARG(QString, preferredStartNodeId));
}

void FlowRunnerManager::runSingleNode(const QString &flowId, const QString &nodeId, FlowNodeType type,
                                      const QString &title, const QJsonObject &config, const QByteArray &flowData,
                                      const QHash<QString, QJsonObject> &preservedOutputs)
{
    if (flowId.isEmpty())
        return;

    FlowRunner *runner = ensureRunner(flowId);
    if (queryRunnerRunning(runner)) {
        emit logMessage(QStringLiteral("流程正在运行，忽略单节点运行请求"), QStringLiteral("WARNING"));
        return;
    }

    QMetaObject::invokeMethod(runner, "runSingleNode", Qt::QueuedConnection,
                              Q_ARG(QString, nodeId), Q_ARG(FlowNodeType, type),
                              Q_ARG(QString, title), Q_ARG(QJsonObject, config),
                              Q_ARG(QByteArray, flowData), Q_ARG(PreservedNodeOutputs, preservedOutputs));
}
