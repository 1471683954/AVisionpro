#ifndef FLOWEDITORWINDOW_H
#define FLOWEDITORWINDOW_H

#include <QJsonObject>
#include <QMainWindow>
#include <QVector>
#include "FlowNodeTypes.h"

class FlowScene;
class FlowCanvasView;
class FlowNodeItem;
class FlowConnectionItem;
class FlowNodePaletteWidget;
class FlowNodeInfoPanel;
class QListWidget;
class QLabel;
class QPushButton;
class QAction;

struct FlowDefinition {
    QString id;
    QString name;
    QByteArray data;
};

class FlowEditorWindow : public QMainWindow
{
    Q_OBJECT

public:
    explicit FlowEditorWindow(bool readOnly, QWidget *parent = nullptr);

protected:
    void closeEvent(QCloseEvent *event) override;

private slots:
    void onSaveFlow();
    void onRunFlow();
    void onRunNode(FlowNodeItem *node);
    void onRunNodeWithConfig(FlowNodeItem *node, const QString &title, const QJsonObject &config);
    void onFlowSelectionChanged();
    void onAddFlow();
    void onDeleteFlow();
    void onRenameFlow();
    void onRenameNode(FlowNodeItem *node);
    void onNodeSettings(FlowNodeItem *node);
    void onNodeContextMenu(FlowNodeItem *node, const QPoint &screenPos);
    void onConnectionContextMenu(FlowConnectionItem *connection, const QPoint &screenPos);
    void onCanvasContextMenu(const QPoint &screenPos);
    void onConnectionStarted(FlowNodeItem *sourceNode);
    void onConnectionFinished(bool success, const QString &detail);
    void onPaletteNodeActivated(int nodeType);
    void onZoomChanged(int percent);

private:
    void setupToolBar();
    void setupUi();
    void updateRunButtonsEnabled();
    void deleteNode(FlowNodeItem *node);
    void clearCurrentFlow();
    void loadAllFlows();
    void saveAllFlows();
    void refreshFlowList();
    void switchToFlow(int index);
    void storeCurrentFlowData();
    QString nextFlowName() const;
    void addNodeAtCenter(FlowNodeType type);
    void loadInitialFlow();
    QString currentFlowId() const;
    bool isDisplayingFlow(const QString &flowId) const;
    QString selectedStartNodeId() const;
    void refreshMotorAngleNodes(const QString &portId);

    bool m_readOnly;
    bool m_switchingFlow;
    int m_currentFlowIndex;
    FlowScene *m_scene;
    FlowCanvasView *m_view;
    FlowNodePaletteWidget *m_palette;
    FlowNodeInfoPanel *m_infoPanel;
    QListWidget *m_flowList;
    QLabel *m_zoomLabel;
    QVector<FlowDefinition> m_flows;
    QPushButton *m_btnRunFlow;
    QAction *m_actSnapGrid;
};

#endif // FLOWEDITORWINDOW_H
