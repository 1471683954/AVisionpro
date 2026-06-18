#ifndef FLOWRUNNER_H
#define FLOWRUNNER_H

#include <QHash>
#include <QJsonObject>
#include <QObject>
#include <QStack>
#include <QTimer>
#include <QVariant>
#include <QVector>
#include "FlowNodeTypes.h"
#include "Settings/PlcVariableEntry.h"
#include "Settings/VisionServerEntry.h"

class VisionClient;

struct FlowGraphNode {
    QString id;
    FlowNodeType type = FlowNodeType::Delay;
    QString title;
    QJsonObject config;
    double posY = 0;
    QVector<QString> nextIds;
    QHash<int, QString> branchNext;
};

struct BranchMatchResult {
    bool matched = false;
    int branchIndex = -1;
    QString branchName;
    QString targetId;
    QString flowId;
};

struct SavedFlowState {
    QString flowId;
    QString flowName;
    QHash<QString, FlowGraphNode> nodes;
    QHash<QString, QVariant> context;
    QString resumeNodeId;
};

class FlowRunner : public QObject
{
    Q_OBJECT

    friend class FlowRunnerManager;

public:
    Q_INVOKABLE bool isRunning() const;
    Q_INVOKABLE bool isSingleNodeMode() const;
    QString runningFlowId() const;
    QVariant contextValue(const QString &key) const;
    Q_INVOKABLE QJsonObject nodeOutputs(const QString &nodeId) const;
    Q_INVOKABLE QJsonObject nodeInputs(const QString &nodeId) const;
    QString nodeOutputString(const QString &nodeId, const QString &key = QStringLiteral("value")) const;

public slots:
    void runFlow(const QString &flowId, const QString &flowName = QString());
    void runFlowFromData(const QString &flowId, const QString &flowName, const QByteArray &data,
                         const QString &preferredStartNodeId = QString());
    void runSingleNode(const QString &nodeId, FlowNodeType type, const QString &title,
                       const QJsonObject &config, const QByteArray &flowData,
                       const QHash<QString, QJsonObject> &preservedOutputs = QHash<QString, QJsonObject>());

signals:
    void logMessage(const QString &message, const QString &type);
    void flowStarted(const QString &flowId, const QString &flowName);
    void flowFinished(const QString &flowId, bool success);
    void nodeStarted(const QString &nodeId, const QString &nodeTitle);
    void nodeFinished(const QString &nodeId, bool success, qint64 durationMs);
    void displayImageAt(int windowIndex, const QByteArray &data, const QString &varName,
                        bool showResult = false, bool isOk = false);

public slots:
    void onVisionResponse(VisionClient *sender, const QJsonObject &response);

private slots:
    void onDelayTimeout();
    void onResponseTimeout();

private:
    explicit FlowRunner(QObject *parent = nullptr);

    bool loadFlowGraph(const QString &flowId);
    bool loadFlowGraphFromData(const QByteArray &data);
    bool startLoadedFlow(const QString &preferredStartNodeId = QString());
    void runCurrentNode();
    void completeNode(bool success);
    void finishFlow(bool success);
    void goToNode(const QString &nodeId);
    void runBranchTarget(const BranchMatchResult &match);
    QString findFlowEntryNodeId(const QString &preferredStartNodeId = QString()) const;
    QString findComponentEntryNodeId(const QString &nodeId) const;
    QVector<QString> findAllEntryNodeIds() const;
    QString nextNodeId(const QString &nodeId) const;
    BranchMatchResult resolveBranchMatch(const FlowGraphNode &node);
    bool evaluateBranchEntry(const FlowGraphNode &branchNode, const QJsonObject &entry) const;
    bool prepareBranchInputs(const FlowGraphNode &branchNode, QString *errorMessage);
    bool readPlcNodeValue(const FlowGraphNode &readPlcNode, QString *errorMessage);
    bool readVisionVarNodeValue(const FlowGraphNode &readVisionNode, QString *errorMessage);
    QString resolveBranchTargetId(const FlowGraphNode &node, int branchIndex) const;
    QString branchEntryActualValue(const FlowGraphNode &branchNode, const QString &sourceNodeId,
                                   bool *hasValue) const;
    bool startBranchSubFlow(const FlowGraphNode &node, const BranchMatchResult &match);
    void resumeParentFlowAfterSubFlow(bool subFlowSuccess);
    void storeNodeOutput(const FlowGraphNode &node);
    void setNodeOutputs(const QString &nodeId, const QJsonObject &outputs);
    void setNodeInputs(const QString &nodeId, const QJsonObject &inputs);
    void restorePreservedOutputs(const QHash<QString, QJsonObject> &preservedOutputs);
    void clearFlowSession();
    bool isNodeEnabled(const FlowGraphNode &node) const;
    QString resolveRunnableNodeId(const QString &nodeId) const;
    QString resolveNextRunnableNodeId(const QString &fromNodeId) const;
    void skipDisabledNode(const FlowGraphNode &node);
    void emitNodeFinished(const QString &nodeId, bool success);
    PlcVariableEntry findPlcVariable(const QString &variableId) const;
    VisionServerEntry findVisionServer(const QString &serverId) const;
    VisionServerEntry resolveVisionServer(const QString &serverId) const;
    bool ensureRunnerConnected(const VisionServerEntry &server, QString *errorMessage);

    enum class WaitKind {
        None,
        Delay,
        SaveImage,
        VisionRead,
        VisionProcess,
        DisplayView,
        VisionWrite
    };

    QString sendRunnerCommand(const QString &command, const QJsonObject &params, QString *errorMessage);
    bool sendVisionCommand(WaitKind kind, const QString &command, const QJsonObject &params,
                             QString *errorMessage, int timeoutMs = 0);
    void resetAsyncWaitState();
    void acknowledgeVisionResponse();
    int visionReadTimeoutMs(const FlowGraphNode &node, WaitKind kind) const;
    void startResponseTimeout(int timeoutMs);
    void stopResponseTimeout();
    void scheduleCompleteNode(bool success);
    bool isImageVarResponse(const QJsonObject &response, const QJsonValue &varValue) const;
    QString resolveAngleInput(const FlowGraphNode &node, bool *ok) const;
    QString resolvePathSourceValue(const QString &sourceNodeId) const;
    QString resolvePlcPathValue(const QString &variableId) const;
    QString resolveSaveImagePath(const FlowGraphNode &node, QString *errorMessage) const;
    QString resolveMatSourceNodeId(const FlowGraphNode &consumerNode) const;
    bool isMatReadVisionVarNode(const FlowGraphNode &node) const;
    bool matSourceConfig(const QString &sourceNodeId, QString *varName, QString *serverId) const;
    QByteArray cachedMatImage(const QString &sourceNodeId) const;
    void cacheMatImage(const QString &nodeId, const QByteArray &imageData, const QString &varName);
    void handleVisionProcessStatusUpdate(const QJsonObject &response);
    bool resolveBoolSourceValue(const QString &sourceNodeId, bool *value, QString *errorMessage);
    void emitDisplayViewImage(int windowIndex, const QByteArray &imageData, const QString &varName,
                              const FlowGraphNode &node);

    VisionClient *m_activeVisionClient;
    QString m_activeServerId;
    QTimer m_delayTimer;
    QTimer m_responseTimer;
    bool m_running;
    bool m_singleNodeMode;
    bool m_awaitingVisionProcessComplete;
    QString m_singleNodeTitle;
    WaitKind m_waitKind;
    int m_pendingWindowIndex;
    QString m_pendingRequestId;
    QString m_pendingSavePath;
    int m_nodeStepCount = 0;
    QString m_flowId;
    QString m_flowName;
    QString m_currentNodeId;
    QHash<QString, FlowGraphNode> m_nodes;
    QHash<QString, QVector<QString>> m_predecessors;
    QHash<QString, QVariant> m_context;
    QHash<QString, QByteArray> m_matCache;
    QHash<QString, QString> m_matVarCache;
    QHash<QString, qint64> m_nodeStartMs;
    QStack<SavedFlowState> m_savedFlows;
};

#endif // FLOWRUNNER_H
