#ifndef FLOWNODEITEM_H
#define FLOWNODEITEM_H

#include <QGraphicsObject>
#include <QGraphicsSceneMouseEvent>
#include <QElapsedTimer>
#include <QJsonObject>
#include <QTimer>
#include "FlowNodeTypes.h"

class FlowNodeItem : public QGraphicsObject
{
    Q_OBJECT

public:
    explicit FlowNodeItem(FlowNodeType type, const QString &id, QGraphicsItem *parent = nullptr);

    QString nodeId() const;
    FlowNodeType nodeType() const;
    QString title() const;
    void setTitle(const QString &title);
    void setConnectionPending(bool pending);
    bool isConnectionPending() const;
    void setRunState(FlowNodeRunState state);
    FlowNodeRunState runState() const;
    void setRuntimeOutputs(const QJsonObject &outputs);
    QJsonObject runtimeOutputs() const;
    void setRuntimeInputs(const QJsonObject &inputs);
    QJsonObject runtimeInputs() const;
    void clearRuntimeOutputs();
    void clearRuntimeInputs();
    void clearRuntimePorts();
    void setExecutionDurationMs(qint64 durationMs);
    qint64 executionDurationMs() const;
    void setRunning(bool running);
    bool isRunning() const;
    void setRunEnabled(bool enabled);
    bool isRunEnabled() const;
    bool hitRunButton(const QPointF &localPos) const;

    QJsonObject config() const;
    void setConfig(const QJsonObject &config);
    bool isModuleEnabled() const;
    void setModuleEnabled(bool enabled);

    QPointF inputPortScenePos() const;
    QPointF outputPortScenePos() const;
    bool hitInputPort(const QPointF &scenePos) const;
    bool hitOutputPort(const QPointF &scenePos) const;

    QRectF boundingRect() const override;
    void paint(QPainter *painter, const QStyleOptionGraphicsItem *option, QWidget *widget) override;

signals:
    void positionChanged();
    void runRequested();

protected:
    void mousePressEvent(QGraphicsSceneMouseEvent *event) override;
    QVariant itemChange(GraphicsItemChange change, const QVariant &value) override;

private:
    QString m_id;
    FlowNodeType m_type;
    QString m_title;
    bool m_connectionPending = false;
    FlowNodeRunState m_runState = FlowNodeRunState::Idle;
    qint64 m_executionDurationMs = -1;
    QElapsedTimer m_runElapsed;
    QTimer *m_runRefreshTimer = nullptr;
    bool m_runEnabled = true;
    QJsonObject m_config;
    QJsonObject m_runtimeInputs;
    QJsonObject m_runtimeOutputs;
    QString m_elidedTitle;
    int m_elidedTitleWidth = 0;
    static constexpr int kWidth = 176;
    static constexpr int kHeight = 76;
    static constexpr int kPortRadius = 7;
    static constexpr int kPortHitSlop = 12;
    static constexpr int kRunButtonSize = 16;

    QRectF runButtonRect() const;
    void invalidateTitleCache();
    void paintRunButton(QPainter *painter) const;
    void paintRunStateBadge(QPainter *painter) const;
    void paintExecutionDuration(QPainter *painter) const;
    qint64 displayedDurationMs() const;
    QRectF headerRect() const;
    QRectF bodyRect() const;
};

#endif // FLOWNODEITEM_H
