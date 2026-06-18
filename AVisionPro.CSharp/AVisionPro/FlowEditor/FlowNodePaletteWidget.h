#ifndef FLOWNODEPALETTEWIDGET_H
#define FLOWNODEPALETTEWIDGET_H

#include <QWidget>
#include "FlowNodeTypes.h"

class QLineEdit;
class QTimer;
class QTreeWidget;
class QTreeWidgetItem;

class FlowNodePaletteWidget : public QWidget
{
    Q_OBJECT

public:
    explicit FlowNodePaletteWidget(QWidget *parent = nullptr);

    void setReadOnly(bool readOnly);

signals:
    void nodeActivated(int nodeType);

protected:
    bool eventFilter(QObject *watched, QEvent *event) override;

private slots:
    void onSearchTextChanged(const QString &text);
    void onItemDoubleClicked(QTreeWidgetItem *item, int column);
    void applyPendingFilter();

private:
    void buildTree();
    void applyFilter(const QString &filter);
    void startDragForType(FlowNodeType type, QTreeWidgetItem *item);
    QTreeWidgetItem *findItemForType(FlowNodeType type) const;

    QLineEdit *m_searchEdit;
    QTreeWidget *m_tree;
    QTimer *m_filterTimer;
    QString m_pendingFilter;
    bool m_readOnly;
    QTreeWidgetItem *m_dragItem;
    QPoint m_dragStart;
};

#endif // FLOWNODEPALETTEWIDGET_H
