#include "VisionServerSettingsDialog.h"
#include "VisionServerEditDialog.h"
#include "Settings/AppSettings.h"
#include "VisionClient/VisionClientManager.h"

#include <QColor>
#include <QDialogButtonBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QLabel>
#include <QMessageBox>
#include <QPushButton>
#include <QTableWidget>
#include <QTableWidgetItem>
#include <QVBoxLayout>

namespace {

QWidget *wrapTableButton(QWidget *parent, QPushButton *button)
{
    auto *container = new QWidget(parent);
    auto *layout = new QHBoxLayout(container);
    layout->setContentsMargins(4, 4, 4, 4);
    layout->setSpacing(0);
    layout->addWidget(button);
    return container;
}

} // namespace

VisionServerSettingsDialog::VisionServerSettingsDialog(bool readOnly, QWidget *parent)
    : QDialog(parent)
    , m_readOnly(readOnly)
{
    setWindowTitle(QStringLiteral("视觉服务器"));
    setModal(true);
    resize(900, 520);
    setMinimumSize(780, 460);

    m_btnConnectAll = new QPushButton(QStringLiteral("全部连接"), this);
    m_btnDisconnectAll = new QPushButton(QStringLiteral("全部断开"), this);
    m_btnConnectAll->setObjectName(QStringLiteral("btnVisionConnectAll"));
    m_btnDisconnectAll->setObjectName(QStringLiteral("btnVisionDisconnectAll"));
    m_btnConnectAll->setMinimumWidth(96);
    m_btnDisconnectAll->setMinimumWidth(96);
    connect(m_btnConnectAll, &QPushButton::clicked, this, &VisionServerSettingsDialog::onConnectAll);
    connect(m_btnDisconnectAll, &QPushButton::clicked, this, &VisionServerSettingsDialog::onDisconnectAll);

    auto *connRow = new QHBoxLayout;
    connRow->setSpacing(10);
    connRow->addWidget(m_btnConnectAll);
    connRow->addWidget(m_btnDisconnectAll);
    connRow->addStretch();

    m_table = new QTableWidget(this);
    configureTable();

    auto *btnAdd = new QPushButton(QStringLiteral("添加"), this);
    auto *btnEdit = new QPushButton(QStringLiteral("编辑"), this);
    auto *btnRemove = new QPushButton(QStringLiteral("删除"), this);
    connect(btnAdd, &QPushButton::clicked, this, &VisionServerSettingsDialog::onAddServer);
    connect(btnEdit, &QPushButton::clicked, this, &VisionServerSettingsDialog::onEditServer);
    connect(btnRemove, &QPushButton::clicked, this, &VisionServerSettingsDialog::onRemoveServer);

    auto *btnRow = new QHBoxLayout;
    btnRow->setSpacing(8);
    btnRow->addWidget(btnAdd);
    btnRow->addWidget(btnEdit);
    btnRow->addWidget(btnRemove);
    btnRow->addStretch();

    auto *hintLabel = new QLabel(
        QStringLiteral("每个视觉服务器可单独连接；「全部连接/断开」可批量操作。连接状态会保存，下次启动自动恢复。"),
        this);
    hintLabel->setWordWrap(true);
    hintLabel->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Save | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_readOnly) {
            reject();
            return;
        }
        if (m_servers.isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("保存失败"), QStringLiteral("至少保留一个视觉服务器"));
            return;
        }
        saveServers();
        VisionClientManager::instance()->syncServers();
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    if (m_readOnly) {
        buttonBox->button(QDialogButtonBox::Save)->setText(QStringLiteral("关闭"));
        btnAdd->setEnabled(false);
        btnEdit->setEnabled(false);
        btnRemove->setEnabled(false);
        m_btnConnectAll->setEnabled(false);
        m_btnDisconnectAll->setEnabled(false);
    }

    VisionClientManager *manager = VisionClientManager::instance();
    connect(manager, &VisionClientManager::serverConnectionChanged,
            this, &VisionServerSettingsDialog::onServerConnectionChanged);
    connect(manager, &VisionClientManager::serverStatusChanged,
            this, &VisionServerSettingsDialog::onServerStatusChanged);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->setContentsMargins(16, 16, 16, 16);
    mainLayout->setSpacing(12);
    mainLayout->addLayout(connRow);
    mainLayout->addWidget(m_table, 1);
    mainLayout->addLayout(btnRow);
    mainLayout->addWidget(hintLabel);
    mainLayout->addWidget(buttonBox);

    loadServers();
    refreshTable();
    updateConnectionButtons();
}

QVector<VisionServerEntry> VisionServerSettingsDialog::servers() const
{
    return m_servers;
}

void VisionServerSettingsDialog::loadServers()
{
    m_servers = AppSettings::instance()->visionServers();
}

void VisionServerSettingsDialog::configureTable()
{
    m_table->setColumnCount(6);
    m_table->setHorizontalHeaderLabels({
        QStringLiteral("名称"),
        QStringLiteral("地址"),
        QStringLiteral("端口"),
        QStringLiteral("自动重连"),
        QStringLiteral("状态"),
        QStringLiteral("操作")
    });
    m_table->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_table->setSelectionMode(QAbstractItemView::SingleSelection);
    m_table->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_table->setAlternatingRowColors(true);
    m_table->setWordWrap(false);
    m_table->verticalHeader()->setVisible(false);
    m_table->verticalHeader()->setDefaultSectionSize(42);
    m_table->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);

    QHeaderView *header = m_table->horizontalHeader();
    header->setStretchLastSection(false);
    header->setDefaultAlignment(Qt::AlignLeft | Qt::AlignVCenter);
    header->setMinimumSectionSize(56);
    header->setSectionResizeMode(0, QHeaderView::Stretch);
    header->setSectionResizeMode(1, QHeaderView::Stretch);
    header->setSectionResizeMode(2, QHeaderView::Fixed);
    header->setSectionResizeMode(3, QHeaderView::Fixed);
    header->setSectionResizeMode(4, QHeaderView::Fixed);
    header->setSectionResizeMode(5, QHeaderView::Fixed);
    m_table->setColumnWidth(2, 72);
    m_table->setColumnWidth(3, 80);
    m_table->setColumnWidth(4, 96);
    m_table->setColumnWidth(5, 88);
}

void VisionServerSettingsDialog::refreshTable()
{
    VisionClientManager *manager = VisionClientManager::instance();
    m_servers = AppSettings::instance()->visionServers();

    m_table->setRowCount(m_servers.size());
    for (int i = 0; i < m_servers.size(); ++i) {
        const VisionServerEntry &server = m_servers.at(i);
        m_table->setRowHeight(i, 42);

        m_table->setItem(i, 0, new QTableWidgetItem(server.name));
        m_table->setItem(i, 1, new QTableWidgetItem(server.host));
        m_table->setItem(i, 2, new QTableWidgetItem(QString::number(server.port)));
        m_table->setItem(i, 3, new QTableWidgetItem(server.autoReconnect ? QStringLiteral("是")
                                                                         : QStringLiteral("否")));

        const QString statusText = manager->connectionStatusText(server.id);
        const bool connected = manager->isConnected(server.id);
        auto *statusItem = new QTableWidgetItem(statusText);
        statusItem->setForeground(statusColor(statusText, connected));
        m_table->setItem(i, 4, statusItem);

        const QString serverId = server.id;
        auto *btn = new QPushButton(actionButtonText(serverId), this);
        btn->setObjectName(QStringLiteral("btnVisionServerConn"));
        btn->setMinimumWidth(72);
        btn->setEnabled(!m_readOnly);
        connect(btn, &QPushButton::clicked, this, [this, serverId]() {
            toggleServerConnection(serverId);
        });
        m_table->setCellWidget(i, 5, wrapTableButton(m_table, btn));
    }

    if (!m_servers.isEmpty())
        m_table->selectRow(qMax(0, currentRow()));
}

QColor VisionServerSettingsDialog::statusColor(const QString &statusText, bool connected) const
{
    if (connected || statusText == QStringLiteral("已连接"))
        return QColor(QStringLiteral("#5dd39e"));
    if (statusText == QStringLiteral("连接中...") || statusText == QStringLiteral("正在连接..."))
        return QColor(QStringLiteral("#ffd060"));
    if (statusText.contains(QStringLiteral("拒绝"))
        || statusText.contains(QStringLiteral("错误"))
        || statusText.contains(QStringLiteral("网络"))) {
        return QColor(QStringLiteral("#e07070"));
    }
    return QColor(QStringLiteral("#9aa8b8"));
}

QString VisionServerSettingsDialog::actionButtonText(const QString &serverId) const
{
    VisionClientManager *manager = VisionClientManager::instance();
    if (manager->isConnected(serverId))
        return QStringLiteral("断开");
    if (manager->isConnecting(serverId))
        return QStringLiteral("取消");
    return QStringLiteral("连接");
}

int VisionServerSettingsDialog::rowForServerId(const QString &serverId) const
{
    for (int i = 0; i < m_servers.size(); ++i) {
        if (m_servers.at(i).id == serverId)
            return i;
    }
    return -1;
}

void VisionServerSettingsDialog::updateConnectionRow(int row)
{
    if (row < 0 || row >= m_servers.size())
        return;

    VisionClientManager *manager = VisionClientManager::instance();
    const VisionServerEntry &server = m_servers.at(row);
    const QString statusText = manager->connectionStatusText(server.id);
    const bool connected = manager->isConnected(server.id);

    if (QTableWidgetItem *statusItem = m_table->item(row, 4)) {
        statusItem->setText(statusText);
        statusItem->setForeground(statusColor(statusText, connected));
    }

    QWidget *cell = m_table->cellWidget(row, 5);
    if (auto *btn = cell ? cell->findChild<QPushButton *>() : nullptr) {
        btn->setText(actionButtonText(server.id));
        btn->setEnabled(!m_readOnly);
    }
}

void VisionServerSettingsDialog::saveServers()
{
    AppSettings *settings = AppSettings::instance();
    settings->setVisionServers(m_servers);
    settings->save();
}

int VisionServerSettingsDialog::currentRow() const
{
    const QList<QTableWidgetItem *> selected = m_table->selectedItems();
    if (selected.isEmpty())
        return -1;
    return selected.first()->row();
}

void VisionServerSettingsDialog::toggleServerConnection(const QString &serverId)
{
    VisionClientManager *manager = VisionClientManager::instance();
    if (manager->isConnected(serverId) || manager->isConnecting(serverId))
        manager->disconnectServer(serverId);
    else
        manager->connectServer(serverId);

    updateConnectionRow(rowForServerId(serverId));
    updateConnectionButtons();
}

void VisionServerSettingsDialog::updateConnectionButtons()
{
    VisionClientManager *manager = VisionClientManager::instance();
    const int total = m_servers.size();
    const int connected = manager->connectedCount();

    int activeOrConnecting = 0;
    for (const VisionServerEntry &server : m_servers) {
        if (manager->isConnected(server.id) || manager->isConnecting(server.id))
            ++activeOrConnecting;
    }

    m_btnConnectAll->setEnabled(!m_readOnly && connected < total);
    m_btnDisconnectAll->setEnabled(!m_readOnly && activeOrConnecting > 0);
}

void VisionServerSettingsDialog::onConnectAll()
{
    VisionClientManager::instance()->connectAll();
    for (int row = 0; row < m_servers.size(); ++row)
        updateConnectionRow(row);
    updateConnectionButtons();
}

void VisionServerSettingsDialog::onDisconnectAll()
{
    VisionClientManager::instance()->disconnectAll();
    for (int row = 0; row < m_servers.size(); ++row)
        updateConnectionRow(row);
    updateConnectionButtons();
}

void VisionServerSettingsDialog::onServerConnectionChanged(const QString &serverId, bool /*connected*/)
{
    updateConnectionRow(rowForServerId(serverId));
    updateConnectionButtons();
}

void VisionServerSettingsDialog::onServerStatusChanged(const QString &serverId, const QString & /*statusText*/)
{
    updateConnectionRow(rowForServerId(serverId));
    updateConnectionButtons();
}

void VisionServerSettingsDialog::onAddServer()
{
    VisionServerEntry entry;
    VisionServerEditDialog dialog(entry, this);
    if (dialog.exec() != QDialog::Accepted)
        return;
    m_servers.append(dialog.entry());
    refreshTable();
    m_table->selectRow(m_servers.size() - 1);
}

void VisionServerSettingsDialog::onEditServer()
{
    const int row = currentRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要编辑的服务器"));
        return;
    }

    VisionServerEditDialog dialog(m_servers.at(row), this);
    if (dialog.exec() != QDialog::Accepted)
        return;
    m_servers[row] = dialog.entry();
    saveServers();
    VisionClientManager::instance()->syncServers();

    if (m_servers.at(row).connectionEnabled)
        VisionClientManager::instance()->connectServer(m_servers.at(row).id);

    refreshTable();
    m_table->selectRow(row);
}

void VisionServerSettingsDialog::onRemoveServer()
{
    const int row = currentRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要删除的服务器"));
        return;
    }
    if (m_servers.size() <= 1) {
        QMessageBox::warning(this, QStringLiteral("删除失败"), QStringLiteral("至少保留一个视觉服务器"));
        return;
    }

    const VisionServerEntry server = m_servers.at(row);
    const auto reply = QMessageBox::question(
        this, QStringLiteral("确认删除"),
        QStringLiteral("确定删除服务器 \"%1\" 吗？").arg(server.name));
    if (reply != QMessageBox::Yes)
        return;

    VisionClientManager::instance()->disconnectServer(server.id);
    m_servers.removeAt(row);

    saveServers();
    VisionClientManager::instance()->syncServers();
    refreshTable();
}
