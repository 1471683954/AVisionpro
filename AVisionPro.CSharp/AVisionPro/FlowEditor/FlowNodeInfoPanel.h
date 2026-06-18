#ifndef FLOWNODEINFOPANEL_H
#define FLOWNODEINFOPANEL_H

#include <QFrame>

class FlowScene;
class FlowNodeItem;
class QLabel;
class QScrollArea;
class QVBoxLayout;

class FlowNodeInfoPanel : public QFrame
{
    Q_OBJECT

public:
    explicit FlowNodeInfoPanel(QWidget *parent = nullptr);

    void updateFromScene(FlowScene *scene);
    void refresh();

    void setActiveFlowId(const QString &flowId);

private:
    void showEmpty();
    void showMultiple(int count);
    void showNode(FlowScene *scene, FlowNodeItem *node);
    QLabel *createSectionTitle(const QString &text, QWidget *parent);
    QLabel *createSectionBody(QWidget *parent);

    FlowScene *m_scene = nullptr;
    FlowNodeItem *m_node = nullptr;

    QWidget *m_contentWidget = nullptr;
    QVBoxLayout *m_contentLayout = nullptr;
    QLabel *m_emptyLabel = nullptr;
    QLabel *m_lblTitle = nullptr;
    QLabel *m_lblType = nullptr;
    QLabel *m_lblDesc = nullptr;
    QLabel *m_lblStatus = nullptr;
    QLabel *m_lblInputs = nullptr;
    QLabel *m_lblOutputs = nullptr;
    QLabel *m_lblConfig = nullptr;
    QLabel *m_lblConnections = nullptr;
    QLabel *m_lblRuntime = nullptr;
    QString m_flowId;
};

#endif // FLOWNODEINFOPANEL_H
