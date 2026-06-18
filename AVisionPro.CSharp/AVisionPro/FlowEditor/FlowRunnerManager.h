#ifndef FLOWRUNNERMANAGER_H
#define FLOWRUNNERMANAGER_H

#include <QByteArray>
#include <QHash>
#include <QJsonObject>
#include <QMutex>
#include <QObject>
#include <QString>
#include <QThread>

#include "FlowNodeTypes.h"

class FlowRunner;

class FlowRunnerManager : public QObject
{
    Q_OBJECT

public:
    static FlowRunnerManager *instance();

    bool isFlowRunning(const QString &flowId) const;
    bool isAnyRunning() const;
    FlowRunner *runnerForFlow(const QString &flowId) const;

    void runFlow(const QString &flowId, const QString &flowName = QString());
    void runFlowFromData(const QString &flowId, const QString &flowName, const QByteArray &data,
                         const QString &preferredStartNodeId = QString());
    void runSingleNode(const QString &flowId, const QString &nodeId, FlowNodeType type,
                       const QString &title, const QJsonObject &config, const QByteArray &flowData,
                       const QHash<QString, QJsonObject> &preservedOutputs = QHash<QString, QJsonObject>());

signals:
    void logMessage(const QString &message, const QString &type);
    void flowStarted(const QString &flowId, const QString &flowName);
    void flowFinished(const QString &flowId, bool success);
    void nodeStarted(const QString &flowId, const QString &nodeId, const QString &nodeTitle);
    void nodeFinished(const QString &flowId, const QString &nodeId, bool success, qint64 durationMs);
    void displayImageAt(int windowIndex, const QByteArray &data, const QString &varName,
                        bool showResult = false, bool isOk = false);

private:
    explicit FlowRunnerManager(QObject *parent = nullptr);

    FlowRunner *ensureRunner(const QString &flowId);
    void wireRunner(FlowRunner *runner, const QString &flowId);

    struct RunnerContext {
        QThread *thread = nullptr;
        FlowRunner *runner = nullptr;
    };

    mutable QMutex m_mutex;
    QHash<QString, RunnerContext> m_runners;
};

#endif // FLOWRUNNERMANAGER_H
