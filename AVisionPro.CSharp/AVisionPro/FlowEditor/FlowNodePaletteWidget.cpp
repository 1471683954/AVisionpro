#include "FlowNodePaletteWidget.h"
#include "FlowCanvasView.h"

#include <QApplication>
#include <QDrag>
#include <QEvent>
#include <QHBoxLayout>
#include <QLabel>
#include <QLineEdit>
#include <QMimeData>
#include <QMouseEvent>
#include <QTimer>
#include <QTreeWidget>
#include <QVBoxLayout>

FlowNodePaletteWidget::FlowNodePaletteWidget(QWidget *parent)
    : QWidget(parent)
    , m_filterTimer(new QTimer(this))
    , m_readOnly(false)
    , m_dragItem(nullptr)
{
    auto *layout = new QVBoxLayout(this);
    layout->setContentsMargins(0, 0, 0, 0);
    layout->setSpacing(6);

    auto *title = new QLabel(QStringLiteral("模块库"), this);
    title->setObjectName(QStringLiteral("flowPaletteTitle"));
    layout->addWidget(title);

    m_searchEdit = new QLineEdit(this);
    m_searchEdit->setObjectName(QStringLiteral("flowPaletteSearch"));
    m_searchEdit->setPlaceholderText(QStringLiteral("搜索模块..."));
    m_searchEdit->setClearButtonEnabled(true);
    layout->addWidget(m_searchEdit);

    m_tree = new QTreeWidget(this);
    m_tree->setObjectName(QStringLiteral("flowPaletteTree"));
    m_tree->setHeaderHidden(true);
    m_tree->setIndentation(14);
    m_tree->setRootIsDecorated(true);
    m_tree->setDragEnabled(false);
    m_tree->setSelectionMode(QAbstractItemView::SingleSelection);
    m_tree->setFocusPolicy(Qt::NoFocus);
    m_tree->viewport()->installEventFilter(this);
    layout->addWidget(m_tree, 1);

    auto *hint = new QLabel(QStringLiteral("拖到画布添加\n双击添加到视图中心"), this);
    hint->setObjectName(QStringLiteral("flowPaletteHint"));
    hint->setWordWrap(true);
    layout->addWidget(hint);

    m_filterTimer->setSingleShot(true);
    m_filterTimer->setInterval(120);
    connect(m_filterTimer, &QTimer::timeout, this, &FlowNodePaletteWidget::applyPendingFilter);
    connect(m_searchEdit, &QLineEdit::textChanged, this, &FlowNodePaletteWidget::onSearchTextChanged);
    connect(m_tree, &QTreeWidget::itemDoubleClicked, this, &FlowNodePaletteWidget::onItemDoubleClicked);

    buildTree();
}

void FlowNodePaletteWidget::setReadOnly(bool readOnly)
{
    m_readOnly = readOnly;
    m_searchEdit->setEnabled(!readOnly);
    m_tree->setEnabled(!readOnly);
}

void FlowNodePaletteWidget::buildTree()
{
    m_tree->clear();

    const FlowNodeCategory categories[] = {
        FlowNodeCategory::Control,
        FlowNodeCategory::Plc,
        FlowNodeCategory::Vision,
        FlowNodeCategory::Logic,
        FlowNodeCategory::Serial,
    };

    for (FlowNodeCategory category : categories) {
        auto *categoryItem = new QTreeWidgetItem(m_tree);
        categoryItem->setText(0, flowNodeCategoryName(category));
        categoryItem->setFlags(Qt::ItemIsEnabled);
        categoryItem->setExpanded(true);
        categoryItem->setData(0, Qt::UserRole, -1);

        const QColor accent = flowNodeCategoryColor(category);
        categoryItem->setForeground(0, accent.lighter(130));

        for (FlowNodeType type : flowNodeTypesInCategory(category)) {
            const QString name = flowNodeTypeName(type);
            const QString hint = flowNodeTypeHint(type);

            auto *item = new QTreeWidgetItem(categoryItem);
            item->setText(0, QStringLiteral("%1  %2").arg(flowNodeTypeIcon(type), name));
            item->setToolTip(0, hint);
            item->setData(0, Qt::UserRole, static_cast<int>(type));
            item->setData(0, Qt::UserRole + 1, name);
            item->setData(0, Qt::UserRole + 2, hint);
            item->setForeground(0, QColor(QStringLiteral("#dce4ec")));
        }
    }
}

void FlowNodePaletteWidget::applyFilter(const QString &filter)
{
    const QString keyword = filter.trimmed();

    for (int i = 0; i < m_tree->topLevelItemCount(); ++i) {
        QTreeWidgetItem *categoryItem = m_tree->topLevelItem(i);
        int visibleCount = 0;

        for (int j = 0; j < categoryItem->childCount(); ++j) {
            QTreeWidgetItem *item = categoryItem->child(j);
            const QString name = item->data(0, Qt::UserRole + 1).toString();
            const QString hint = item->data(0, Qt::UserRole + 2).toString();
            const bool visible = keyword.isEmpty()
                || name.contains(keyword, Qt::CaseInsensitive)
                || hint.contains(keyword, Qt::CaseInsensitive);
            item->setHidden(!visible);
            if (visible)
                ++visibleCount;
        }

        categoryItem->setHidden(visibleCount == 0);
    }
}

void FlowNodePaletteWidget::onSearchTextChanged(const QString &text)
{
    m_pendingFilter = text;
    m_filterTimer->start();
}

void FlowNodePaletteWidget::applyPendingFilter()
{
    applyFilter(m_pendingFilter);
}

void FlowNodePaletteWidget::onItemDoubleClicked(QTreeWidgetItem *item, int /*column*/)
{
    if (m_readOnly || !item)
        return;
    const int typeValue = item->data(0, Qt::UserRole).toInt();
    if (typeValue < 0)
        return;
    emit nodeActivated(typeValue);
}

QTreeWidgetItem *FlowNodePaletteWidget::findItemForType(FlowNodeType type) const
{
    const int target = static_cast<int>(type);
    for (int i = 0; i < m_tree->topLevelItemCount(); ++i) {
        QTreeWidgetItem *category = m_tree->topLevelItem(i);
        for (int j = 0; j < category->childCount(); ++j) {
            QTreeWidgetItem *child = category->child(j);
            if (child->data(0, Qt::UserRole).toInt() == target)
                return child;
        }
    }
    return nullptr;
}

void FlowNodePaletteWidget::startDragForType(FlowNodeType type, QTreeWidgetItem *item)
{
    if (!item)
        return;

    auto *mime = new QMimeData;
    mime->setData(FlowCanvasView::kFlowNodeMimeType, QByteArray::number(static_cast<int>(type)));

    QDrag drag(this);
    drag.setMimeData(mime);
    drag.setPixmap(item->treeWidget()->viewport()->grab(item->treeWidget()->visualItemRect(item)));
    drag.setHotSpot(QPoint(drag.pixmap().width() / 2, drag.pixmap().height() / 2));
    drag.exec(Qt::CopyAction);
    m_dragItem = nullptr;
}

bool FlowNodePaletteWidget::eventFilter(QObject *watched, QEvent *event)
{
    if (m_readOnly || watched != m_tree->viewport())
        return QWidget::eventFilter(watched, event);

    if (event->type() == QEvent::MouseButtonPress) {
        auto *mouseEvent = static_cast<QMouseEvent *>(event);
        if (mouseEvent->button() == Qt::LeftButton) {
            m_dragItem = m_tree->itemAt(mouseEvent->pos());
            m_dragStart = mouseEvent->pos();
        }
    } else if (event->type() == QEvent::MouseMove && m_dragItem) {
        auto *mouseEvent = static_cast<QMouseEvent *>(event);
        if ((mouseEvent->buttons() & Qt::LeftButton)
            && (mouseEvent->pos() - m_dragStart).manhattanLength() >= QApplication::startDragDistance()) {
            const int typeValue = m_dragItem->data(0, Qt::UserRole).toInt();
            if (typeValue >= 0)
                startDragForType(static_cast<FlowNodeType>(typeValue), m_dragItem);
            return true;
        }
    } else if (event->type() == QEvent::MouseButtonRelease) {
        m_dragItem = nullptr;
    }

    return QWidget::eventFilter(watched, event);
}
