#include "FlowScene.h"
#include "FlowConnectionItem.h"
#include "FlowNodeConfigDefaults.h"
#include "FlowNodeItem.h"

#include <QGraphicsSceneContextMenuEvent>
#include <QGraphicsSceneMouseEvent>
#include <QApplication>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QPainter>
#include <QPixmap>
#include <QSet>
#include <QUuid>
#include <algorithm>
#include <cmath>
#include <QtMath>

namespace {

QPixmap gridBackgroundTile()
{
    const int gridStep = static_cast<int>(FlowScene::gridSize());
    const int bigGridSize = gridStep * 5;
    QPixmap tile(bigGridSize, bigGridSize);
    tile.fill(QColor(QStringLiteral("#141c26")));

    QPainter painter(&tile);
    painter.setRenderHint(QPainter::Antialiasing, false);

    QPen finePen(QColor(QStringLiteral("#1e2a36")));
    finePen.setWidth(1);
    painter.setPen(finePen);
    for (int x = gridStep; x < bigGridSize; x += gridStep)
        painter.drawLine(x, 0, x, bigGridSize);
    for (int y = gridStep; y < bigGridSize; y += gridStep)
        painter.drawLine(0, y, bigGridSize, y);

    QPen coarsePen(QColor(QStringLiteral("#283848")));
    coarsePen.setWidth(1);
    painter.setPen(coarsePen);
    painter.drawLine(0, 0, bigGridSize, 0);
    painter.drawLine(0, 0, 0, bigGridSize);
    return tile;
}

} // namespace

FlowScene::FlowScene(QObject *parent)
    : QGraphicsScene(parent)
    , m_readOnly(false)
    , m_draggingConnection(false)
    , m_snapToGrid(true)
    , m_pendingSource(nullptr)
    , m_connectionPreview(nullptr)
{
    setSceneRect(-2000, -2000, 4000, 4000);
}

bool FlowScene::snapToGrid() const
{
    return m_snapToGrid;
}

void FlowScene::setSnapToGrid(bool enabled)
{
    m_snapToGrid = enabled;
}

qreal FlowScene::gridSize()
{
    return 20.0;
}

void FlowScene::setReadOnly(bool readOnly)
{
    m_readOnly = readOnly;
    if (m_readOnly)
        cancelPendingConnection();
}

bool FlowScene::isReadOnly() const
{
    return m_readOnly;
}

FlowNodeItem *FlowScene::pendingSource() const
{
    return m_pendingSource;
}

FlowNodeItem *FlowScene::nodeById(const QString &id) const
{
    return m_nodes.value(id, nullptr);
}

QVector<FlowNodeItem *> FlowScene::predecessorNodes(FlowNodeItem *node) const
{
    QVector<FlowNodeItem *> result;
    if (!node)
        return result;
    for (FlowConnectionItem *connection : m_connections) {
        if (connection->toNode() == node && connection->fromNode())
            result.append(connection->fromNode());
    }
    return result;
}

QVector<FlowNodeItem *> FlowScene::successorNodes(FlowNodeItem *node) const
{
    QVector<FlowNodeItem *> result;
    if (!node)
        return result;
    for (FlowConnectionItem *connection : m_connections) {
        if (connection->fromNode() == node && connection->toNode())
            result.append(connection->toNode());
    }
    return result;
}

QVector<FlowNodeLink> FlowScene::outgoingLinks(FlowNodeItem *node) const
{
    QVector<FlowNodeLink> result;
    if (!node)
        return result;
    for (FlowConnectionItem *connection : m_connections) {
        if (connection->fromNode() != node || !connection->toNode())
            continue;
        FlowNodeLink link;
        link.node = connection->toNode();
        link.branchIndex = connection->branchIndex();
        result.append(link);
    }
    return result;
}

void FlowScene::setPendingSource(FlowNodeItem *node)
{
    if (m_pendingSource == node)
        return;
    if (m_pendingSource)
        m_pendingSource->setConnectionPending(false);
    m_pendingSource = node;
    if (m_pendingSource)
        m_pendingSource->setConnectionPending(true);
}

void FlowScene::cancelPendingConnection()
{
    m_draggingConnection = false;
    m_connectionPressPos = QPointF();
    clearConnectionPreview();
    setPendingSource(nullptr);
}

void FlowScene::clearConnectionPreview()
{
    m_previewLastPos = QPointF();
    if (!m_connectionPreview)
        return;
    removeItem(m_connectionPreview);
    delete m_connectionPreview;
    m_connectionPreview = nullptr;
}

void FlowScene::updateConnectionPreview(const QPointF &scenePos)
{
    if (!m_pendingSource)
        return;

    if (!m_previewLastPos.isNull() && QLineF(m_previewLastPos, scenePos).length() < 4.0)
        return;
    m_previewLastPos = scenePos;

    const QPointF start = m_pendingSource->outputPortScenePos();
    const QPainterPath path = FlowConnectionItem::buildPath(start, scenePos);

    if (!m_connectionPreview) {
        m_connectionPreview = new QGraphicsPathItem;
        m_connectionPreview->setPen(QPen(QColor(QStringLiteral("#3ddc84")), 2, Qt::DashLine));
        m_connectionPreview->setZValue(0.5);
        m_connectionPreview->setCacheMode(QGraphicsItem::DeviceCoordinateCache);
        addItem(m_connectionPreview);
    }
    m_connectionPreview->setPath(path);
}

void FlowScene::startConnectionFrom(FlowNodeItem *node)
{
    if (m_readOnly || !node)
        return;
    m_draggingConnection = false;
    m_connectionPressPos = node->outputPortScenePos();
    setPendingSource(node);
    updateConnectionPreview(m_connectionPressPos);
    emit connectionStarted(node);
}

void FlowScene::wireNodeSignals(FlowNodeItem *node)
{
    if (!node)
        return;
    connect(node, &FlowNodeItem::runRequested, this, [this, node]() {
        emit nodeRunRequested(node);
    });
}

FlowNodeItem *FlowScene::addNode(FlowNodeType type, const QPointF &scenePos)
{
    const QString id = QUuid::createUuid().toString(QUuid::WithoutBraces);
    auto *node = new FlowNodeItem(type, id);
    node->setPos(scenePos - QPointF(node->boundingRect().width() / 2.0, node->boundingRect().height() / 2.0));
    addItem(node);
    m_nodes.insert(id, node);
    wireNodeSignals(node);
    return node;
}

bool FlowScene::createConnection(FlowNodeItem *fromNode, FlowNodeItem *toNode)
{
    if (!fromNode || !toNode || fromNode == toNode)
        return false;
    if (!connectionRejectReason(fromNode, toNode).isEmpty())
        return false;

    const bool fromBranch = fromNode->nodeType() == FlowNodeType::Branch;

    if (!fromBranch) {
        for (int i = m_connections.size() - 1; i >= 0; --i) {
            FlowConnectionItem *conn = m_connections.at(i);
            if (conn->fromNode() == fromNode)
                deleteConnection(conn);
        }
    } else {
        for (FlowConnectionItem *conn : m_connections) {
            if (conn->fromNode() == fromNode && conn->toNode() == toNode)
                return false;
        }
    }

    for (int i = m_connections.size() - 1; i >= 0; --i) {
        FlowConnectionItem *conn = m_connections.at(i);
        if (conn->toNode() == toNode)
            deleteConnection(conn);
    }

    int branchIndex = -1;
    if (fromBranch) {
        branchIndex = nextAvailableBranchIndex(fromNode);
        if (branchIndex < 0)
            return false;
    }

    auto *connection = new FlowConnectionItem(fromNode, toNode);
    if (fromBranch)
        connection->setBranchIndex(branchIndex);
    addItem(connection);
    m_connections.append(connection);
    return true;
}

void FlowScene::deleteNode(FlowNodeItem *node)
{
    if (!node)
        return;

    if (m_pendingSource == node)
        cancelPendingConnection();

    for (int i = m_connections.size() - 1; i >= 0; --i) {
        FlowConnectionItem *conn = m_connections.at(i);
        if (conn->fromNode() == node || conn->toNode() == node)
            deleteConnection(conn);
    }
    m_nodes.remove(node->nodeId());
    removeItem(node);
    delete node;
}

void FlowScene::deleteConnection(FlowConnectionItem *connection)
{
    if (!connection)
        return;
    m_connections.removeAll(connection);
    removeItem(connection);
    delete connection;
}

void FlowScene::ensureBranchRowCount(FlowNodeItem *branchNode, int minRows)
{
    if (!branchNode || branchNode->nodeType() != FlowNodeType::Branch)
        return;

    minRows = qMax(1, minRows);
    QJsonObject config = branchNode->config();
    QJsonArray branches = config.value(QStringLiteral("branches")).toArray();
    const int before = branches.size();
    while (branches.size() < minRows) {
        const int n = branches.size() + 1;
        branches.append(defaultBranchEntry(QStringLiteral("分支%1").arg(n)));
    }
    if (branches.size() != before) {
        config[QStringLiteral("branches")] = branches;
        branchNode->setConfig(config);
    }
}

void FlowScene::alignBranchConnections(FlowNodeItem *branchNode)
{
    if (!branchNode)
        return;

    int maxIndex = -1;
    for (FlowConnectionItem *conn : m_connections) {
        if (conn->fromNode() == branchNode && conn->branchIndex() >= 0)
            maxIndex = qMax(maxIndex, conn->branchIndex());
    }
    ensureBranchRowCount(branchNode, maxIndex + 1);
}

void FlowScene::removeBranchConnectionAt(FlowNodeItem *branchNode, int rowIndex)
{
    if (!branchNode)
        return;

    for (int i = m_connections.size() - 1; i >= 0; --i) {
        FlowConnectionItem *conn = m_connections.at(i);
        if (conn->fromNode() == branchNode && conn->branchIndex() == rowIndex) {
            m_connections.removeAt(i);
            removeItem(conn);
            delete conn;
            break;
        }
    }
}

void FlowScene::setBranchConnectionAt(FlowNodeItem *branchNode, int rowIndex, FlowNodeItem *toNode)
{
    if (!branchNode || branchNode->nodeType() != FlowNodeType::Branch || rowIndex < 0)
        return;

    for (int i = m_connections.size() - 1; i >= 0; --i) {
        FlowConnectionItem *conn = m_connections.at(i);
        if (conn->fromNode() == branchNode && conn->branchIndex() == rowIndex) {
            m_connections.removeAt(i);
            removeItem(conn);
            delete conn;
            break;
        }
    }

    if (!toNode || toNode == branchNode)
        return;
    if (!connectionRejectReason(branchNode, toNode).isEmpty())
        return;

    for (int i = m_connections.size() - 1; i >= 0; --i) {
        FlowConnectionItem *conn = m_connections.at(i);
        if (conn->toNode() == toNode) {
            m_connections.removeAt(i);
            removeItem(conn);
            delete conn;
        }
    }

    auto *connection = new FlowConnectionItem(branchNode, toNode);
    connection->setBranchIndex(rowIndex);
    addItem(connection);
    m_connections.append(connection);
}

void FlowScene::trimBranchConnectionsToRowCount(FlowNodeItem *branchNode, int rowCount)
{
    if (!branchNode || rowCount < 0)
        return;

    for (int i = m_connections.size() - 1; i >= 0; --i) {
        FlowConnectionItem *conn = m_connections.at(i);
        if (conn->fromNode() == branchNode && conn->branchIndex() >= rowCount) {
            m_connections.removeAt(i);
            removeItem(conn);
            delete conn;
        }
    }
}

int FlowScene::nextAvailableBranchIndex(FlowNodeItem *branchNode)
{
    if (!branchNode || branchNode->nodeType() != FlowNodeType::Branch)
        return 0;

    int rowCount = qMax(1, branchNode->config().value(QStringLiteral("branches")).toArray().size());
    QSet<int> usedIndices;
    for (FlowConnectionItem *conn : m_connections) {
        if (conn->fromNode() == branchNode)
            usedIndices.insert(conn->branchIndex());
    }

    for (int index = 0; index < rowCount; ++index) {
        if (!usedIndices.contains(index))
            return index;
    }

    ensureBranchRowCount(branchNode, rowCount + 1);
    return rowCount;
}

void FlowScene::deleteSelectedItems()
{
    QSet<FlowNodeItem *> nodesToDelete;
    QSet<FlowConnectionItem *> connectionsToDelete;

    for (QGraphicsItem *item : selectedItems()) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(item))
            nodesToDelete.insert(node);
        else if (auto *connection = dynamic_cast<FlowConnectionItem *>(item))
            connectionsToDelete.insert(connection);
    }

    if (nodesToDelete.isEmpty() && connectionsToDelete.isEmpty())
        return;

    for (FlowConnectionItem *connection : m_connections) {
        if (nodesToDelete.contains(connection->fromNode())
            || nodesToDelete.contains(connection->toNode())) {
            connectionsToDelete.insert(connection);
        }
    }

    for (FlowConnectionItem *connection : connectionsToDelete)
        deleteConnection(connection);

    const QList<FlowNodeItem *> nodes = nodesToDelete.values();
    for (FlowNodeItem *node : nodes)
        deleteNode(node);
}

void FlowScene::clearFlow()
{
    cancelPendingConnection();

    for (FlowConnectionItem *connection : m_connections)
        delete connection;
    m_connections.clear();

    for (FlowNodeItem *node : m_nodes)
        delete node;
    m_nodes.clear();
    clear();
}

QByteArray FlowScene::exportData() const
{
    QJsonArray nodeArray;
    for (FlowNodeItem *node : m_nodes) {
        QJsonObject obj;
        obj[QStringLiteral("id")] = node->nodeId();
        obj[QStringLiteral("type")] = static_cast<int>(node->nodeType());
        obj[QStringLiteral("title")] = node->title();
        obj[QStringLiteral("config")] = node->config();
        obj[QStringLiteral("x")] = node->pos().x();
        obj[QStringLiteral("y")] = node->pos().y();
        nodeArray.append(obj);
    }

    QJsonArray connArray;
    for (FlowConnectionItem *connection : m_connections) {
        QJsonObject obj;
        obj[QStringLiteral("from")] = connection->fromNode()->nodeId();
        obj[QStringLiteral("to")] = connection->toNode()->nodeId();
        if (connection->branchIndex() >= 0)
            obj[QStringLiteral("branchIndex")] = connection->branchIndex();
        connArray.append(obj);
    }

    QJsonObject root;
    root[QStringLiteral("nodes")] = nodeArray;
    root[QStringLiteral("connections")] = connArray;
    return QJsonDocument(root).toJson(QJsonDocument::Compact);
}

void FlowScene::importData(const QByteArray &json)
{
    clearFlow();
    if (json.isEmpty())
        return;

    const QJsonObject root = QJsonDocument::fromJson(json).object();
    const QJsonArray nodeArray = root.value(QStringLiteral("nodes")).toArray();
    for (const QJsonValue &value : nodeArray) {
        const QJsonObject obj = value.toObject();
        const QString id = obj.value(QStringLiteral("id")).toString();
        const FlowNodeType type = static_cast<FlowNodeType>(obj.value(QStringLiteral("type")).toInt());
        if (type == FlowNodeType::Start || type == FlowNodeType::End
            || type == FlowNodeType::Condition)
            continue;
        auto *node = new FlowNodeItem(type, id);
        const QString title = obj.value(QStringLiteral("title")).toString();
        if (!title.isEmpty())
            node->setTitle(title);
        node->setConfig(obj.value(QStringLiteral("config")).toObject());
        node->setPos(obj.value(QStringLiteral("x")).toDouble(), obj.value(QStringLiteral("y")).toDouble());
        addItem(node);
        m_nodes.insert(id, node);
        wireNodeSignals(node);
    }

    struct PendingImportConn {
        FlowNodeItem *from;
        FlowNodeItem *to;
        double toY;
        int branchIndex;
    };
    QVector<PendingImportConn> importConns;
    const QJsonArray connArray = root.value(QStringLiteral("connections")).toArray();
    for (const QJsonValue &value : connArray) {
        const QJsonObject obj = value.toObject();
        FlowNodeItem *fromNode = m_nodes.value(obj.value(QStringLiteral("from")).toString());
        FlowNodeItem *toNode = m_nodes.value(obj.value(QStringLiteral("to")).toString());
        if (fromNode && toNode) {
            importConns.append({fromNode, toNode, toNode->pos().y(),
                                obj.value(QStringLiteral("branchIndex")).toInt(-1)});
        }
    }
    std::sort(importConns.begin(), importConns.end(), [](const PendingImportConn &a, const PendingImportConn &b) {
        return a.toY < b.toY;
    });
    QHash<FlowNodeItem *, int> branchAutoIndex;
    for (const PendingImportConn &conn : importConns) {
        if (conn.from->nodeType() == FlowNodeType::Branch) {
            int branchIndex = conn.branchIndex;
            if (branchIndex < 0)
                branchIndex = branchAutoIndex.value(conn.from, 0);
            branchAutoIndex.insert(conn.from, branchIndex + 1);

            if (connectionExists(conn.from, conn.to))
                continue;
            for (int i = m_connections.size() - 1; i >= 0; --i) {
                FlowConnectionItem *existing = m_connections.at(i);
                if (existing->toNode() == conn.to)
                    deleteConnection(existing);
            }
            auto *connection = new FlowConnectionItem(conn.from, conn.to);
            connection->setBranchIndex(branchIndex);
            addItem(connection);
            m_connections.append(connection);
        } else {
            createConnection(conn.from, conn.to);
        }
    }

    for (FlowNodeItem *node : m_nodes) {
        if (node->nodeType() == FlowNodeType::Branch)
            alignBranchConnections(node);
    }
}

QVector<FlowNodeItem *> FlowScene::sortedNodesTopDown() const
{
    QVector<FlowNodeItem *> nodes = m_nodes.values().toVector();
    std::sort(nodes.begin(), nodes.end(), [](FlowNodeItem *a, FlowNodeItem *b) {
        return a->pos().y() < b->pos().y();
    });
    return nodes;
}

void FlowScene::mousePressEvent(QGraphicsSceneMouseEvent *event)
{
    if (!m_readOnly && event->button() == Qt::LeftButton) {
        FlowNodeItem *clickedOutput = nodeAtPort(event->scenePos(), false);

        if (clickedOutput) {
            if (m_pendingSource == clickedOutput) {
                cancelPendingConnection();
                emit connectionFinished(false, QStringLiteral("连线已取消"));
            } else {
                m_draggingConnection = false;
                m_connectionPressPos = event->scenePos();
                setPendingSource(clickedOutput);
                updateConnectionPreview(event->scenePos());
                emit connectionStarted(clickedOutput);
            }
            event->accept();
            return;
        }

        if (m_pendingSource) {
            tryFinishPendingConnection(event->scenePos());
            event->accept();
            return;
        }
    }

    QGraphicsScene::mousePressEvent(event);
}

void FlowScene::mouseMoveEvent(QGraphicsSceneMouseEvent *event)
{
    if (m_pendingSource) {
        if (!m_draggingConnection
            && QLineF(m_connectionPressPos, event->scenePos()).length() > QApplication::startDragDistance()) {
            m_draggingConnection = true;
        }
        updateConnectionPreview(event->scenePos());
        event->accept();
        return;
    }
    QGraphicsScene::mouseMoveEvent(event);
}

void FlowScene::mouseReleaseEvent(QGraphicsSceneMouseEvent *event)
{
    if (!m_readOnly && m_pendingSource && event->button() == Qt::LeftButton && m_draggingConnection) {
        tryFinishPendingConnection(event->scenePos());
        event->accept();
        return;
    }

    QGraphicsScene::mouseReleaseEvent(event);
}

void FlowScene::mouseDoubleClickEvent(QGraphicsSceneMouseEvent *event)
{
    if (event->button() == Qt::LeftButton) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(itemAt(event->scenePos(), QTransform()))) {
            if (!node->hitInputPort(event->scenePos()) && !node->hitOutputPort(event->scenePos())) {
                emit nodeSettingsRequested(node);
                event->accept();
                return;
            }
        }
    }
    QGraphicsScene::mouseDoubleClickEvent(event);
}

void FlowScene::contextMenuEvent(QGraphicsSceneContextMenuEvent *event)
{
    if (FlowConnectionItem *connection = connectionAt(event->scenePos())) {
        emit connectionContextMenuRequested(connection, event->screenPos());
        event->accept();
        return;
    }

    if (auto *node = dynamic_cast<FlowNodeItem *>(itemAt(event->scenePos(), QTransform()))) {
        emit nodeContextMenuRequested(node, event->screenPos());
        event->accept();
        return;
    }
    emit canvasContextMenuRequested(event->screenPos());
    event->accept();
}

void FlowScene::drawBackground(QPainter *painter, const QRectF &rect)
{
    static const QPixmap gridTile = gridBackgroundTile();
    const int tileW = gridTile.width();
    const int tileH = gridTile.height();

    qreal offsetX = std::fmod(rect.left(), tileW);
    if (offsetX < 0)
        offsetX += tileW;
    qreal offsetY = std::fmod(rect.top(), tileH);
    if (offsetY < 0)
        offsetY += tileH;

    painter->drawTiledPixmap(rect, gridTile, QPointF(offsetX, offsetY));
}

FlowNodeItem *FlowScene::nodeAtPort(const QPointF &scenePos, bool inputPort) const
{
    const QList<QGraphicsItem *> itemsAtPos = items(scenePos);
    for (QGraphicsItem *item : itemsAtPos) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(item)) {
            if (inputPort && node->hitInputPort(scenePos))
                return node;
            if (!inputPort && node->hitOutputPort(scenePos))
                return node;
        }
    }
    return nullptr;
}

FlowNodeItem *FlowScene::findConnectionTarget(const QPointF &scenePos) const
{
    if (FlowNodeItem *target = nodeAtPort(scenePos, true))
        return target;

    const QList<QGraphicsItem *> itemsAtPos = items(scenePos);
    for (QGraphicsItem *item : itemsAtPos) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(item))
            return node;
    }

    const QRectF searchRect(scenePos.x() - 16.0, scenePos.y() - 16.0, 32.0, 32.0);
    for (QGraphicsItem *item : items(searchRect, Qt::IntersectsItemShape)) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(item))
            return node;
    }
    return nullptr;
}

QString FlowScene::connectionRejectReason(FlowNodeItem *fromNode, FlowNodeItem *toNode) const
{
    if (!fromNode || !toNode || fromNode == toNode)
        return QStringLiteral("请选择不同的目标节点");
    if (connectionExists(fromNode, toNode))
        return QString();

    return QString();
}

void FlowScene::tryFinishPendingConnection(const QPointF &scenePos)
{
    if (!m_pendingSource)
        return;

    FlowNodeItem *targetNode = findConnectionTarget(scenePos);
    if (!targetNode) {
        if (m_draggingConnection) {
            cancelPendingConnection();
            emit connectionFinished(false, QStringLiteral("请连接到目标节点"));
        }
        return;
    }

    if (targetNode == m_pendingSource) {
        cancelPendingConnection();
        emit connectionFinished(false, QStringLiteral("请选择不同的目标节点"));
        return;
    }

    const QString rejectReason = connectionRejectReason(m_pendingSource, targetNode);
    if (!rejectReason.isEmpty()) {
        cancelPendingConnection();
        emit connectionFinished(false, rejectReason);
        return;
    }

    FlowNodeItem *sourceNode = m_pendingSource;
    const bool ok = createConnection(sourceNode, targetNode);
    int createdBranchIndex = -1;
    if (ok && sourceNode && sourceNode->nodeType() == FlowNodeType::Branch) {
        for (FlowConnectionItem *conn : m_connections) {
            if (conn->fromNode() == sourceNode && conn->toNode() == targetNode) {
                createdBranchIndex = conn->branchIndex();
                break;
            }
        }
    }
    cancelPendingConnection();
    if (ok && createdBranchIndex >= 0) {
        emit connectionFinished(true, QStringLiteral("分支连线 %1 已创建").arg(branchIndexMark(createdBranchIndex)));
        return;
    }
    emit connectionFinished(ok, ok ? QStringLiteral("顺序连线已更新")
                                   : QStringLiteral("连线失败"));
}

bool FlowScene::connectionExists(FlowNodeItem *fromNode, FlowNodeItem *toNode) const
{
    for (FlowConnectionItem *connection : m_connections) {
        if (connection->fromNode() == fromNode && connection->toNode() == toNode)
            return true;
    }
    return false;
}

FlowConnectionItem *FlowScene::connectionAt(const QPointF &scenePos) const
{
    for (FlowConnectionItem *connection : m_connections) {
        if (connection->shape().contains(connection->mapFromScene(scenePos)))
            return connection;
    }
    return nullptr;
}
