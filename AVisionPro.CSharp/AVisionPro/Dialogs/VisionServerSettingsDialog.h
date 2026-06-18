#ifndef VISIONSERVERSETTINGSDIALOG_H
#define VISIONSERVERSETTINGSDIALOG_H

#include <QDialog>
#include <QVector>
#include "Settings/VisionServerEntry.h"

class QPushButton;
class QTableWidget;

class VisionServerSettingsDialog : public QDialog
{
    Q_OBJECT

public:
    explicit VisionServerSettingsDialog(bool readOnly, QWidget *parent = nullptr);

    QVector<VisionServerEntry> servers() const;

private slots:
    void onAddServer();
    void onEditServer();
    void onRemoveServer();
    void onConnectAll();
    void onDisconnectAll();
    void onServerConnectionChanged(const QString &serverId, bool connected);
    void onServerStatusChanged(const QString &serverId, const QString &statusText);

private:
    void loadServers();
    void configureTable();
    void refreshTable();
    void updateConnectionRow(int row);
    int rowForServerId(const QString &serverId) const;
    QColor statusColor(const QString &statusText, bool connected) const;
    QString actionButtonText(const QString &serverId) const;
    void saveServers();
    int currentRow() const;
    void toggleServerConnection(const QString &serverId);
    void updateConnectionButtons();

    bool m_readOnly;
    QVector<VisionServerEntry> m_servers;
    QTableWidget *m_table;
    QPushButton *m_btnConnectAll;
    QPushButton *m_btnDisconnectAll;
};

#endif // VISIONSERVERSETTINGSDIALOG_H
