#ifndef PLCFLOWTRIGGERMONITOR_H
#define PLCFLOWTRIGGERMONITOR_H

#include <QObject>
#include <QHash>
#include <QTimer>

class PlcFlowTriggerMonitor : public QObject
{
    Q_OBJECT

public:
    static PlcFlowTriggerMonitor *instance();

    void start();
    void stop();
    void reloadConfig();

signals:
    void flowTriggered(const QString &flowId, const QString &flowName,
                       const QString &variableName, const QString &fromValue, const QString &toValue);

private slots:
    void onPoll();

private:
    explicit PlcFlowTriggerMonitor(QObject *parent = nullptr);

    QTimer m_timer;
    QHash<QString, QString> m_lastValues;
    bool m_hasInitialValues;
};

#endif // PLCFLOWTRIGGERMONITOR_H
