#ifndef APPSETTINGS_H
#define APPSETTINGS_H

#include <QString>
#include <QVector>
#include "VisionServerEntry.h"
#include "PlcVariableEntry.h"
#include "PlcFlowTriggerEntry.h"
#include "SerialPortEntry.h"
#include "GlobalVariableEntry.h"

class AppSettings
{
public:
    static AppSettings *instance();

    QString plcIp() const;
    int plcRack() const;
    int plcSlot() const;
    int plcDbNumber() const;
    int plcPollIntervalMs() const;

    void setPlcIp(const QString &ip);
    void setPlcRack(int rack);
    void setPlcSlot(int slot);
    void setPlcDbNumber(int dbNumber);
    void setPlcPollIntervalMs(int intervalMs);
    bool plcConnectionEnabled() const;
    void setPlcConnectionEnabled(bool enabled);

    QString serialPortName() const;
    int serialBaudRate() const;
    int serialDataBits() const;
    QString serialParity() const;
    QString serialStopBits() const;
    QString serialFlowControl() const;
    bool serialConnectionEnabled() const;
    void setSerialPortName(const QString &portName);
    void setSerialBaudRate(int baudRate);
    void setSerialDataBits(int dataBits);
    void setSerialParity(const QString &parity);
    void setSerialStopBits(const QString &stopBits);
    void setSerialFlowControl(const QString &flowControl);
    void setSerialConnectionEnabled(bool enabled);

    QVector<SerialPortEntry> serialPorts() const;
    void setSerialPorts(const QVector<SerialPortEntry> &ports);
    int selectedSerialIndex() const;
    void setSelectedSerialIndex(int index);
    SerialPortEntry selectedSerialPort() const;
    SerialPortEntry serialPortAt(int index) const;
    int indexOfSerialPort(const QString &id) const;
    SerialPortEntry serialPortById(const QString &id) const;

    double motorCurrentAngle(const QString &portId) const;
    void setMotorCurrentAngle(const QString &portId, double degrees, bool persist = true);
    /** 发送帧内相对转动量（°；正=往小角转，负=往大角转） */
    bool sendMotorRelativeMove(const QString &portId, float speedPercent, double frameAngleDegrees,
                               QString *errorMessage = nullptr);
    bool moveMotorToTarget(const QString &portId, float speedPercent, double targetDegrees, QString *errorMessage = nullptr);
    bool moveMotorHome(const QString &portId, float speedPercent, double homingDeltaDegrees, QString *errorMessage = nullptr);

    QVector<PlcVariableEntry> plcVariables() const;
    void setPlcVariables(const QVector<PlcVariableEntry> &variables);

    QVector<PlcFlowTriggerEntry> plcFlowTriggers() const;
    void setPlcFlowTriggers(const QVector<PlcFlowTriggerEntry> &triggers);

    int layoutRows() const;
    int layoutCols() const;
    void setLayoutGrid(int rows, int cols);

    QVector<VisionServerEntry> visionServers() const;
    void setVisionServers(const QVector<VisionServerEntry> &servers);
    int selectedServerIndex() const;
    void setSelectedServerIndex(int index);
    VisionServerEntry selectedServer() const;
    VisionServerEntry serverAt(int index) const;
    int indexOfServer(const QString &id) const;
    VisionServerEntry serverById(const QString &id) const;

    QVector<GlobalVariableGroup> globalVariableGroups() const;
    void setGlobalVariableGroups(const QVector<GlobalVariableGroup> &groups);
    QVector<GlobalVariableEntry> globalVariables() const;
    void setGlobalVariables(const QVector<GlobalVariableEntry> &variables);
    GlobalVariableGroup globalVariableGroupById(const QString &id) const;
    GlobalVariableEntry globalVariableById(const QString &id) const;
    GlobalVariableEntry globalVariableByName(const QString &groupId, const QString &name) const;
    QString globalVariableValue(const QString &id) const;
    bool setGlobalVariableValue(const QString &id, const QString &value, bool persist = true);

    void load();
    void save();

private:
    AppSettings();

    QString m_plcIp;
    int m_plcRack;
    int m_plcSlot;
    int m_plcDbNumber;
    int m_plcPollIntervalMs;
    bool m_plcConnectionEnabled;
    QVector<SerialPortEntry> m_serialPorts;
    int m_selectedSerialIndex;
    QVector<PlcVariableEntry> m_plcVariables;
    QVector<PlcFlowTriggerEntry> m_plcFlowTriggers;
    int m_layoutRows;
    int m_layoutCols;
    QVector<VisionServerEntry> m_visionServers;
    int m_selectedServerIndex;
    QVector<GlobalVariableGroup> m_globalVariableGroups;
    QVector<GlobalVariableEntry> m_globalVariables;
};

inline QString layoutGridDisplayName(int rows, int cols)
{
    return QStringLiteral("%1 行 × %2 列").arg(rows).arg(cols);
}

inline bool isValidLayoutGrid(int rows, int cols)
{
    return rows >= 1 && cols >= 1;
}

#endif // APPSETTINGS_H
