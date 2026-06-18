#include "FlowNodeItem.h"
#include "FlowNodeConfigDefaults.h"
#include "FlowScene.h"
#include "Settings/AppSettings.h"
#include "Settings/SerialPortEntry.h"

#include <QFont>
#include <QFontMetrics>
#include <QGraphicsScene>
#include <QPainter>
#include <QStyleOptionGraphicsItem>
#include <QtMath>

namespace {

QString motorNodeSubtitle(const QJsonObject &config, bool moduleEnabled)
{
    if (!moduleEnabled)
        return QStringLiteral("已禁用 · 流程运行时将跳过");
    const QString portId = config.value(QStringLiteral("serialPortId")).toString();
    if (portId.isEmpty())
        return QStringLiteral("未选择串口");
    const SerialPortEntry port = AppSettings::instance()->serialPortById(portId);
    const QString portName = !port.name.isEmpty() ? port.name
                             : (!port.portName.isEmpty() ? port.portName : portId);
    const double angle = AppSettings::instance()->motorCurrentAngle(portId);
    return QStringLiteral("%1 · 当前 %2°").arg(portName).arg(angle, 0, 'f', 3);
}

} // namespace

FlowNodeItem::FlowNodeItem(FlowNodeType type, const QString &id, QGraphicsItem *parent)
    : QGraphicsObject(parent)
    , m_id(id)
    , m_type(type)
    , m_title(flowNodeTypeName(type))
    , m_config(defaultConfigForNodeType(type))
{
    setFlags(QGraphicsItem::ItemIsMovable | QGraphicsItem::ItemIsSelectable | QGraphicsItem::ItemSendsGeometryChanges);
    setCacheMode(QGraphicsItem::DeviceCoordinateCache);
    setZValue(2);
}

QString FlowNodeItem::nodeId() const
{
    return m_id;
}

FlowNodeType FlowNodeItem::nodeType() const
{
    return m_type;
}

QString FlowNodeItem::title() const
{
    return m_title;
}

void FlowNodeItem::setTitle(const QString &title)
{
    if (m_title == title)
        return;
    m_title = title;
    invalidateTitleCache();
    update();
}

void FlowNodeItem::setConnectionPending(bool pending)
{
    if (m_connectionPending == pending)
        return;
    m_connectionPending = pending;
    update();
}

bool FlowNodeItem::isConnectionPending() const
{
    return m_connectionPending;
}

void FlowNodeItem::setRunState(FlowNodeRunState state)
{
    if (m_runState == state)
        return;

    if (state == FlowNodeRunState::Running) {
        m_runElapsed.start();
        if (!m_runRefreshTimer) {
            m_runRefreshTimer = new QTimer(this);
            m_runRefreshTimer->setInterval(100);
            connect(m_runRefreshTimer, &QTimer::timeout, this, [this]() { update(); });
        }
        m_runRefreshTimer->start();
    } else if (m_runRefreshTimer) {
        m_runRefreshTimer->stop();
    }

    m_runState = state;
    update();
}

FlowNodeRunState FlowNodeItem::runState() const
{
    return m_runState;
}

void FlowNodeItem::setRuntimeOutputs(const QJsonObject &outputs)
{
    m_runtimeOutputs = outputs;
}

QJsonObject FlowNodeItem::runtimeOutputs() const
{
    return m_runtimeOutputs;
}

void FlowNodeItem::setRuntimeInputs(const QJsonObject &inputs)
{
    m_runtimeInputs = inputs;
}

QJsonObject FlowNodeItem::runtimeInputs() const
{
    return m_runtimeInputs;
}

void FlowNodeItem::clearRuntimeOutputs()
{
    m_runtimeOutputs = QJsonObject();
}

void FlowNodeItem::clearRuntimeInputs()
{
    m_runtimeInputs = QJsonObject();
}

void FlowNodeItem::clearRuntimePorts()
{
    clearRuntimeOutputs();
    clearRuntimeInputs();
}

void FlowNodeItem::setExecutionDurationMs(qint64 durationMs)
{
    if (m_executionDurationMs == durationMs)
        return;
    m_executionDurationMs = durationMs;
    update();
}

qint64 FlowNodeItem::executionDurationMs() const
{
    return m_executionDurationMs;
}

qint64 FlowNodeItem::displayedDurationMs() const
{
    if (m_runState == FlowNodeRunState::Running && m_runElapsed.isValid())
        return m_runElapsed.elapsed();
    return m_executionDurationMs;
}

void FlowNodeItem::setRunning(bool running)
{
    setRunState(running ? FlowNodeRunState::Running : FlowNodeRunState::Idle);
}

bool FlowNodeItem::isRunning() const
{
    return m_runState == FlowNodeRunState::Running;
}

void FlowNodeItem::setRunEnabled(bool enabled)
{
    if (m_runEnabled == enabled)
        return;
    m_runEnabled = enabled;
    update();
}

bool FlowNodeItem::isRunEnabled() const
{
    return m_runEnabled;
}

QJsonObject FlowNodeItem::config() const
{
    return m_config;
}

void FlowNodeItem::setConfig(const QJsonObject &config)
{
    m_config = config;
    update();
}

bool FlowNodeItem::isModuleEnabled() const
{
    return m_config.value(QStringLiteral("enabled")).toBool(true);
}

void FlowNodeItem::setModuleEnabled(bool enabled)
{
    if (isModuleEnabled() == enabled)
        return;
    m_config[QStringLiteral("enabled")] = enabled;
    update();
}

QPointF FlowNodeItem::inputPortScenePos() const
{
    return mapToScene(QPointF(kWidth / 2.0, 0));
}

QPointF FlowNodeItem::outputPortScenePos() const
{
    return mapToScene(QPointF(kWidth / 2.0, kHeight));
}

bool FlowNodeItem::hitInputPort(const QPointF &scenePos) const
{
    return QLineF(inputPortScenePos(), scenePos).length() <= kPortRadius + kPortHitSlop;
}

bool FlowNodeItem::hitOutputPort(const QPointF &scenePos) const
{
    return QLineF(outputPortScenePos(), scenePos).length() <= kPortRadius + kPortHitSlop;
}

bool FlowNodeItem::hitRunButton(const QPointF &localPos) const
{
    return m_runEnabled && runButtonRect().contains(localPos);
}

QRectF FlowNodeItem::runButtonRect() const
{
    return QRectF(kWidth - kRunButtonSize - 8, 10, kRunButtonSize, kRunButtonSize);
}

QRectF FlowNodeItem::headerRect() const
{
    return QRectF(0, 0, kWidth, 24);
}

void FlowNodeItem::invalidateTitleCache()
{
    m_elidedTitleWidth = 0;
    m_elidedTitle.clear();
}

QRectF FlowNodeItem::bodyRect() const
{
    return QRectF(0, 24, kWidth, kHeight - 24);
}

void FlowNodeItem::paintRunButton(QPainter *painter) const
{
    const QRectF btnRect = runButtonRect();
    painter->setPen(QPen(m_runEnabled ? QColor(QStringLiteral("#3ddc84")) : QColor(QStringLiteral("#4a5560")), 1));
    painter->setBrush(m_runEnabled ? QColor(QStringLiteral("#1e4030")) : QColor(QStringLiteral("#252c34")));
    painter->drawRoundedRect(btnRect, 4, 4);

    const QPointF center = btnRect.center() + QPointF(1.0, 0);
    const qreal s = kRunButtonSize * 0.26;
    QPolygonF triangle;
    triangle << QPointF(center.x() - s, center.y() - s * 1.2)
             << QPointF(center.x() - s, center.y() + s * 1.2)
             << QPointF(center.x() + s * 1.4, center.y());
    painter->setPen(Qt::NoPen);
    painter->setBrush(m_runEnabled ? QColor(QStringLiteral("#3ddc84")) : QColor(QStringLiteral("#6a7580")));
    painter->drawPolygon(triangle);
}

void FlowNodeItem::paintRunStateBadge(QPainter *painter) const
{
    const QString label = flowNodeRunStateName(m_runState);
    const QColor stateColor = flowNodeRunStateColor(m_runState);

    QFont badgeFont = painter->font();
    badgeFont.setPixelSize(10);
    badgeFont.setBold(m_runState == FlowNodeRunState::Running);
    painter->setFont(badgeFont);

    const QFontMetrics fm(badgeFont);
    const int textWidth = fm.horizontalAdvance(label);
    const int badgeW = textWidth + 12;
    const int badgeH = 16;
    const QRectF badge(kWidth - badgeW - 8, kHeight - badgeH - 8, badgeW, badgeH);

    QColor bg = stateColor;
    bg.setAlpha(m_runState == FlowNodeRunState::Idle ? 40 : 55);
    painter->setPen(QPen(stateColor, 1));
    painter->setBrush(bg);
    painter->drawRoundedRect(badge, 3, 3);
    painter->setPen(stateColor.lighter(m_runState == FlowNodeRunState::Idle ? 110 : 130));
    painter->drawText(badge, Qt::AlignCenter, label);
}

void FlowNodeItem::paintExecutionDuration(QPainter *painter) const
{
    QFont timeFont = painter->font();
    timeFont.setPixelSize(10);
    painter->setFont(timeFont);

    const QString text = QStringLiteral("耗时 %1").arg(formatExecutionDurationMs(displayedDurationMs()));
    const QColor color = m_runState == FlowNodeRunState::Running
        ? QColor(QStringLiteral("#ffd060"))
        : QColor(QStringLiteral("#8a9aaa"));

    painter->setPen(color);
    painter->drawText(QRectF(8, kHeight - 22, kWidth - 80, 16), Qt::AlignVCenter | Qt::AlignLeft, text);
}

QRectF FlowNodeItem::boundingRect() const
{
    const qreal portMargin = kPortRadius + 3;
    return QRectF(-2, -portMargin, kWidth + 4, kHeight + portMargin * 2);
}

void FlowNodeItem::paint(QPainter *painter, const QStyleOptionGraphicsItem *option, QWidget * /*widget*/)
{
    Q_UNUSED(option)
    const FlowNodeCategory category = flowNodeCategory(m_type);
    const QColor accent = flowNodeCategoryColor(category);
    const QColor baseColor = flowNodeTypeColor(m_type);
    const bool selected = isSelected();
    const bool pending = m_connectionPending;
    const bool moduleEnabled = isModuleEnabled();
    const FlowNodeRunState runState = m_runState;

    if (!moduleEnabled)
        painter->setOpacity(0.52);

    QRectF shadowRect(2, 2, kWidth, kHeight);
    painter->setPen(Qt::NoPen);
    painter->setBrush(QColor(0, 0, 0, 60));
    painter->drawRoundedRect(shadowRect, 8, 8);

    const QColor defaultBorder = accent.lighter(135);
    painter->setPen(QPen(defaultBorder, 2));
    painter->setBrush(QColor(QStringLiteral("#1a222c")));
    painter->drawRoundedRect(QRectF(1, 1, kWidth - 2, kHeight - 2), 8, 8);

    painter->setPen(Qt::NoPen);
    painter->setBrush(runState == FlowNodeRunState::Idle ? accent : flowNodeRunStateColor(runState));
    painter->drawRoundedRect(QRectF(0, 0, 5, kHeight), 4, 4);

    const QRectF header = headerRect();
    QLinearGradient headerGrad(header.topLeft(), header.bottomLeft());
    headerGrad.setColorAt(0, baseColor.lighter(108));
    headerGrad.setColorAt(1, baseColor.darker(115));
    painter->setBrush(headerGrad);
    painter->setPen(Qt::NoPen);
    painter->drawRoundedRect(QRectF(5, 0, kWidth - 5, header.height()), 0, 0);
    painter->drawRect(QRectF(5, header.height() - 8, kWidth - 5, 8));

    QFont iconFont = painter->font();
    iconFont.setPixelSize(13);
    iconFont.setBold(true);
    painter->setFont(iconFont);
    painter->setPen(QColor(QStringLiteral("#ffffff")));
    painter->drawText(QRectF(12, 2, 22, 20), Qt::AlignCenter, flowNodeTypeIcon(m_type));

    QFont titleFont = painter->font();
    titleFont.setPixelSize(13);
    titleFont.setBold(true);
    painter->setFont(titleFont);
    painter->setPen(QColor(QStringLiteral("#f0f4f8")));
    const int titleMaxWidth = kWidth - kRunButtonSize - 40;
    if (m_elidedTitleWidth != titleMaxWidth) {
        m_elidedTitleWidth = titleMaxWidth;
        m_elidedTitle = QFontMetrics(titleFont).elidedText(m_title, Qt::ElideRight, titleMaxWidth);
    }
    painter->drawText(QRectF(34, 3, titleMaxWidth, 18), Qt::AlignVCenter | Qt::AlignLeft, m_elidedTitle);

    QFont subFont = painter->font();
    subFont.setPixelSize(10);
    subFont.setBold(false);
    painter->setFont(subFont);
    painter->setPen(QColor(QStringLiteral("#8a9aaa")));
    if (m_type == FlowNodeType::Branch) {
        const QJsonArray branches = m_config.value(QStringLiteral("branches")).toArray();
        const int branchCount = qMax(1, branches.size());
        int configuredInputs = 0;
        for (const QJsonValue &value : branches) {
            if (!value.toObject().value(QStringLiteral("sourceNodeId")).toString().isEmpty())
                ++configuredInputs;
        }
        const QString branchHint = moduleEnabled
                                       ? QStringLiteral("各条件独立读PLC · %1条分支(%2已配输入)")
                                             .arg(branchCount)
                                             .arg(configuredInputs)
                                       : QStringLiteral("已禁用 · 流程运行时将跳过");
        painter->drawText(QRectF(12, 30, kWidth - 74, 16), Qt::AlignVCenter | Qt::AlignLeft, branchHint);
    } else if (m_type == FlowNodeType::ConvertAngle || m_type == FlowNodeType::HomeAngle) {
        painter->drawText(QRectF(12, 30, kWidth - 74, 16), Qt::AlignVCenter | Qt::AlignLeft,
                          motorNodeSubtitle(m_config, moduleEnabled));
    } else {
        painter->drawText(QRectF(12, 30, kWidth - 74, 16), Qt::AlignVCenter | Qt::AlignLeft,
                          moduleEnabled ? flowNodeTypeHint(m_type)
                                        : QStringLiteral("已禁用 · 流程运行时将跳过"));
    }

    paintRunButton(painter);
    paintRunStateBadge(painter);
    paintExecutionDuration(painter);

    if (runState == FlowNodeRunState::Running) {
        painter->setPen(QPen(flowNodeRunStateColor(FlowNodeRunState::Running), 3));
        painter->setBrush(Qt::NoBrush);
        painter->drawRoundedRect(QRectF(0.5, 0.5, kWidth - 1, kHeight - 1), 8, 8);
    } else if (runState == FlowNodeRunState::Success) {
        painter->setPen(QPen(flowNodeRunStateColor(FlowNodeRunState::Success), 3));
        painter->setBrush(Qt::NoBrush);
        painter->drawRoundedRect(QRectF(0.5, 0.5, kWidth - 1, kHeight - 1), 8, 8);
    } else if (runState == FlowNodeRunState::Error) {
        painter->setPen(QPen(flowNodeRunStateColor(FlowNodeRunState::Error), 3));
        painter->setBrush(Qt::NoBrush);
        painter->drawRoundedRect(QRectF(0.5, 0.5, kWidth - 1, kHeight - 1), 8, 8);
    } else if (pending) {
        painter->setPen(QPen(QColor(QStringLiteral("#3ddc84")), 3, Qt::DashLine));
        painter->setBrush(Qt::NoBrush);
        painter->drawRoundedRect(QRectF(0.5, 0.5, kWidth - 1, kHeight - 1), 8, 8);
    } else if (selected) {
        painter->setPen(QPen(QColor(QStringLiteral("#6bb8ff")), 3));
        painter->setBrush(Qt::NoBrush);
        painter->drawRoundedRect(QRectF(0.5, 0.5, kWidth - 1, kHeight - 1), 8, 8);
    }

    painter->setBrush(QColor(QStringLiteral("#141c26")));
    painter->setPen(QPen(QColor(QStringLiteral("#4da3ff")), pending ? 3 : 2));
    painter->drawEllipse(QPointF(kWidth / 2.0, 0), kPortRadius, kPortRadius);

    painter->setBrush(pending ? QColor(QStringLiteral("#3ddc84")) : QColor(QStringLiteral("#141c26")));
    painter->setPen(QPen(QColor(QStringLiteral("#3ddc84")), pending ? 3 : 2));
    painter->drawEllipse(QPointF(kWidth / 2.0, kHeight), kPortRadius, kPortRadius);

    if (!moduleEnabled)
        painter->setOpacity(1.0);
}

void FlowNodeItem::mousePressEvent(QGraphicsSceneMouseEvent *event)
{
    if (event->button() == Qt::LeftButton && hitRunButton(event->pos())) {
        emit runRequested();
        event->accept();
        return;
    }

    if (event->button() == Qt::LeftButton && (event->modifiers() & Qt::ControlModifier)) {
        setSelected(!isSelected());
        event->accept();
        return;
    }

    QGraphicsObject::mousePressEvent(event);
}

QVariant FlowNodeItem::itemChange(GraphicsItemChange change, const QVariant &value)
{
    if (change == ItemPositionChange && scene()) {
        QPointF pos = value.toPointF();
        if (auto *flowScene = qobject_cast<FlowScene *>(scene())) {
            if (flowScene->snapToGrid()) {
                const qreal grid = FlowScene::gridSize();
                pos.setX(qRound(pos.x() / grid) * grid);
                pos.setY(qRound(pos.y() / grid) * grid);
            }
        }
        return pos;
    }

    if (change == ItemPositionHasChanged) {
        emit positionChanged();
    }
    return QGraphicsObject::itemChange(change, value);
}
