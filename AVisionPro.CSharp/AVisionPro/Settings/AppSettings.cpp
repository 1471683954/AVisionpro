#include "Settings/AppSettings.h"
#include "Settings/AppSettingsSignals.h"

#include "SerialClient/AngleConverter.h"
#include "SerialClient/SerialHelper.h"

#include <QSettings>
#include <QThread>
#include <QtGlobal>

AppSettings *AppSettings::instance()
{
    static AppSettings s_instance;
    return &s_instance;
}

AppSettings::AppSettings()
    : m_plcIp(QStringLiteral("192.168.0.1"))
    , m_plcRack(0)
    , m_plcSlot(1)
    , m_plcDbNumber(1)
    , m_plcPollIntervalMs(500)
    , m_plcConnectionEnabled(false)
    , m_selectedSerialIndex(-1)
    , m_layoutRows(1)
    , m_layoutCols(1)
    , m_selectedServerIndex(-1)
{
    load();
}

QString AppSettings::plcIp() const
{
    return m_plcIp;
}

int AppSettings::plcRack() const
{
    return m_plcRack;
}

int AppSettings::plcSlot() const
{
    return m_plcSlot;
}

int AppSettings::plcDbNumber() const
{
    return m_plcDbNumber;
}

int AppSettings::plcPollIntervalMs() const
{
    return m_plcPollIntervalMs;
}

void AppSettings::setPlcIp(const QString &ip)
{
    m_plcIp = ip;
}

void AppSettings::setPlcRack(int rack)
{
    m_plcRack = rack;
}

void AppSettings::setPlcSlot(int slot)
{
    m_plcSlot = slot;
}

void AppSettings::setPlcDbNumber(int dbNumber)
{
    m_plcDbNumber = dbNumber;
}

void AppSettings::setPlcPollIntervalMs(int intervalMs)
{
    m_plcPollIntervalMs = intervalMs;
}

bool AppSettings::plcConnectionEnabled() const
{
    return m_plcConnectionEnabled;
}

void AppSettings::setPlcConnectionEnabled(bool enabled)
{
    m_plcConnectionEnabled = enabled;
}

QString AppSettings::serialPortName() const
{
    return selectedSerialPort().portName;
}

int AppSettings::serialBaudRate() const
{
    return selectedSerialPort().baudRate;
}

int AppSettings::serialDataBits() const
{
    return selectedSerialPort().dataBits;
}

QString AppSettings::serialParity() const
{
    return selectedSerialPort().parity;
}

QString AppSettings::serialStopBits() const
{
    return selectedSerialPort().stopBits;
}

QString AppSettings::serialFlowControl() const
{
    return selectedSerialPort().flowControl;
}

bool AppSettings::serialConnectionEnabled() const
{
    return selectedSerialPort().connectionEnabled;
}

void AppSettings::setSerialPortName(const QString &portName)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].portName = portName;
}

void AppSettings::setSerialBaudRate(int baudRate)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].baudRate = qMax(300, baudRate);
}

void AppSettings::setSerialDataBits(int dataBits)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].dataBits = dataBits;
}

void AppSettings::setSerialParity(const QString &parity)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].parity = parity;
}

void AppSettings::setSerialStopBits(const QString &stopBits)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].stopBits = stopBits;
}

void AppSettings::setSerialFlowControl(const QString &flowControl)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].flowControl = flowControl;
}

void AppSettings::setSerialConnectionEnabled(bool enabled)
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return;
    m_serialPorts[m_selectedSerialIndex].connectionEnabled = enabled;
}

QVector<SerialPortEntry> AppSettings::serialPorts() const
{
    return m_serialPorts;
}

void AppSettings::setSerialPorts(const QVector<SerialPortEntry> &ports)
{
    QHash<QString, double> preservedAngles;
    for (const SerialPortEntry &entry : m_serialPorts)
        preservedAngles.insert(entry.id, entry.currentAngle);

    m_serialPorts = ports;
    for (SerialPortEntry &entry : m_serialPorts) {
        if (preservedAngles.contains(entry.id))
            entry.currentAngle = preservedAngles.value(entry.id);
    }
    if (m_serialPorts.isEmpty())
        m_serialPorts.append(SerialPortEntry::createDefault());
    if (m_selectedSerialIndex >= m_serialPorts.size())
        m_selectedSerialIndex = -1;
}

int AppSettings::selectedSerialIndex() const
{
    return m_selectedSerialIndex;
}

void AppSettings::setSelectedSerialIndex(int index)
{
    if (index < 0 || index >= m_serialPorts.size())
        m_selectedSerialIndex = -1;
    else
        m_selectedSerialIndex = index;
}

SerialPortEntry AppSettings::selectedSerialPort() const
{
    if (m_selectedSerialIndex < 0 || m_selectedSerialIndex >= m_serialPorts.size())
        return SerialPortEntry();
    return m_serialPorts.at(m_selectedSerialIndex);
}

SerialPortEntry AppSettings::serialPortAt(int index) const
{
    if (index < 0 || index >= m_serialPorts.size())
        return SerialPortEntry();
    return m_serialPorts.at(index);
}

int AppSettings::indexOfSerialPort(const QString &id) const
{
    for (int i = 0; i < m_serialPorts.size(); ++i) {
        if (m_serialPorts.at(i).id == id)
            return i;
    }
    return -1;
}

SerialPortEntry AppSettings::serialPortById(const QString &id) const
{
    const int index = indexOfSerialPort(id);
    if (index < 0)
        return SerialPortEntry();
    return m_serialPorts.at(index);
}

double AppSettings::motorCurrentAngle(const QString &portId) const
{
    return serialPortById(portId).currentAngle;
}

void AppSettings::setMotorCurrentAngle(const QString &portId, double degrees, bool persist)
{
    const int index = indexOfSerialPort(portId);
    if (index < 0)
        return;
    const double previous = m_serialPorts[index].currentAngle;
    m_serialPorts[index].currentAngle = degrees;
    if (persist)
        save();
    if (!qFuzzyCompare(previous, degrees))
        emit AppSettingsSignals::instance()->motorCurrentAngleChanged(portId, degrees);
}

bool AppSettings::sendMotorRelativeMove(const QString &portId, float speedPercent, double frameAngleDegrees,
                                        QString *errorMessage)
{
    return SerialHelper::sendMotorCommand(portId, speedPercent, frameAngleDegrees, errorMessage);
}

bool AppSettings::moveMotorToTarget(const QString &portId, float speedPercent, double targetDegrees,
                                    QString *errorMessage)
{
    const double current = motorCurrentAngle(portId);
    const double target = AngleConverter::motorTargetDegrees(targetDegrees);
    if (!sendMotorRelativeMove(portId, speedPercent, target, errorMessage))
        return false;

    double moveDelta = qAbs(target - current);
    if (moveDelta > AngleConverter::kMotorAngleRange / 2.0)
        moveDelta = AngleConverter::kMotorAngleRange - moveDelta;
    const int waitMs = AngleConverter::estimateMoveDurationMs(moveDelta, speedPercent);
    if (waitMs > 0)
        QThread::msleep(static_cast<unsigned long>(waitMs));

    setMotorCurrentAngle(portId, target);
    return true;
}

bool AppSettings::moveMotorHome(const QString &portId, float speedPercent, double homingDeltaDegrees,
                                QString *errorMessage)
{
    const double current = motorCurrentAngle(portId);
    const double homingTarget = AngleConverter::motorTargetDegrees(homingDeltaDegrees);
    if (!sendMotorRelativeMove(portId, speedPercent, homingTarget, errorMessage))
        return false;

    double moveDelta = qAbs(homingTarget - current);
    if (moveDelta > AngleConverter::kMotorAngleRange / 2.0)
        moveDelta = AngleConverter::kMotorAngleRange - moveDelta;
    const int waitMs = AngleConverter::estimateMoveDurationMs(moveDelta, speedPercent);
    if (waitMs > 0)
        QThread::msleep(static_cast<unsigned long>(waitMs));

    setMotorCurrentAngle(portId, 0.0);
    return true;
}

QVector<PlcVariableEntry> AppSettings::plcVariables() const
{
    return m_plcVariables;
}

void AppSettings::setPlcVariables(const QVector<PlcVariableEntry> &variables)
{
    m_plcVariables = variables;
}

QVector<PlcFlowTriggerEntry> AppSettings::plcFlowTriggers() const
{
    return m_plcFlowTriggers;
}

void AppSettings::setPlcFlowTriggers(const QVector<PlcFlowTriggerEntry> &triggers)
{
    m_plcFlowTriggers = triggers;
}

int AppSettings::layoutRows() const
{
    return m_layoutRows;
}

int AppSettings::layoutCols() const
{
    return m_layoutCols;
}

void AppSettings::setLayoutGrid(int rows, int cols)
{
    if (!isValidLayoutGrid(rows, cols))
        return;
    m_layoutRows = rows;
    m_layoutCols = cols;
}

QVector<VisionServerEntry> AppSettings::visionServers() const
{
    return m_visionServers;
}

void AppSettings::setVisionServers(const QVector<VisionServerEntry> &servers)
{
    m_visionServers = servers;
    if (m_visionServers.isEmpty())
        m_visionServers.append(VisionServerEntry::createDefault());
    if (m_selectedServerIndex >= m_visionServers.size())
        m_selectedServerIndex = -1;
}

int AppSettings::selectedServerIndex() const
{
    return m_selectedServerIndex;
}

void AppSettings::setSelectedServerIndex(int index)
{
    if (index < 0 || index >= m_visionServers.size())
        m_selectedServerIndex = -1;
    else
        m_selectedServerIndex = index;
}

VisionServerEntry AppSettings::selectedServer() const
{
    if (m_selectedServerIndex < 0 || m_selectedServerIndex >= m_visionServers.size())
        return VisionServerEntry();
    return m_visionServers.at(m_selectedServerIndex);
}

VisionServerEntry AppSettings::serverAt(int index) const
{
    if (index < 0 || index >= m_visionServers.size())
        return VisionServerEntry();
    return m_visionServers.at(index);
}

int AppSettings::indexOfServer(const QString &id) const
{
    for (int i = 0; i < m_visionServers.size(); ++i) {
        if (m_visionServers.at(i).id == id)
            return i;
    }
    return -1;
}

VisionServerEntry AppSettings::serverById(const QString &id) const
{
    const int index = indexOfServer(id);
    if (index < 0)
        return VisionServerEntry();
    return m_visionServers.at(index);
}

QVector<GlobalVariableGroup> AppSettings::globalVariableGroups() const
{
    return m_globalVariableGroups;
}

void AppSettings::setGlobalVariableGroups(const QVector<GlobalVariableGroup> &groups)
{
    m_globalVariableGroups = groups;
}

QVector<GlobalVariableEntry> AppSettings::globalVariables() const
{
    return m_globalVariables;
}

void AppSettings::setGlobalVariables(const QVector<GlobalVariableEntry> &variables)
{
    m_globalVariables = variables;
}

GlobalVariableGroup AppSettings::globalVariableGroupById(const QString &id) const
{
    for (const GlobalVariableGroup &group : m_globalVariableGroups) {
        if (group.id == id)
            return group;
    }
    return GlobalVariableGroup();
}

GlobalVariableEntry AppSettings::globalVariableById(const QString &id) const
{
    for (const GlobalVariableEntry &entry : m_globalVariables) {
        if (entry.id == id)
            return entry;
    }
    return GlobalVariableEntry();
}

GlobalVariableEntry AppSettings::globalVariableByName(const QString &groupId, const QString &name) const
{
    for (const GlobalVariableEntry &entry : m_globalVariables) {
        if (entry.groupId == groupId && entry.name == name)
            return entry;
    }
    return GlobalVariableEntry();
}

QString AppSettings::globalVariableValue(const QString &id) const
{
    return globalVariableById(id).value;
}

bool AppSettings::setGlobalVariableValue(const QString &id, const QString &value, bool persist)
{
    for (GlobalVariableEntry &entry : m_globalVariables) {
        if (entry.id != id)
            continue;
        QString valueError;
        if (!validateGlobalVariableValue(entry.dataType, value, &valueError))
            return false;
        entry.value = normalizeGlobalVariableValue(entry.dataType, value);
        if (persist)
            save();
        emit AppSettingsSignals::instance()->globalVariablesChanged();
        return true;
    }
    return false;
}

void AppSettings::load()
{
    QSettings settings;
    settings.beginGroup(QStringLiteral("PLC"));
    m_plcIp = settings.value(QStringLiteral("ip"), m_plcIp).toString();
    m_plcRack = settings.value(QStringLiteral("rack"), m_plcRack).toInt();
    m_plcSlot = settings.value(QStringLiteral("slot"), m_plcSlot).toInt();
    m_plcDbNumber = settings.value(QStringLiteral("dbNumber"), m_plcDbNumber).toInt();
    m_plcPollIntervalMs = settings.value(QStringLiteral("pollIntervalMs"), m_plcPollIntervalMs).toInt();
    m_plcConnectionEnabled = settings.value(QStringLiteral("connectionEnabled"), false).toBool();
    settings.endGroup();

    settings.beginGroup(QStringLiteral("SerialPorts"));
    m_serialPorts.clear();
    const int serialCount = settings.value(QStringLiteral("count"), 0).toInt();
    if (serialCount <= 0) {
        settings.endGroup();
        settings.beginGroup(QStringLiteral("Serial"));
        SerialPortEntry legacyEntry = SerialPortEntry::createDefault();
        legacyEntry.portName = settings.value(QStringLiteral("portName"), legacyEntry.portName).toString();
        legacyEntry.baudRate = settings.value(QStringLiteral("baudRate"), legacyEntry.baudRate).toInt();
        legacyEntry.dataBits = settings.value(QStringLiteral("dataBits"), legacyEntry.dataBits).toInt();
        legacyEntry.parity = settings.value(QStringLiteral("parity"), legacyEntry.parity).toString();
        legacyEntry.stopBits = settings.value(QStringLiteral("stopBits"), legacyEntry.stopBits).toString();
        legacyEntry.flowControl = settings.value(QStringLiteral("flowControl"), legacyEntry.flowControl).toString();
        legacyEntry.connectionEnabled = settings.value(QStringLiteral("connectionEnabled"), false).toBool();
        legacyEntry.currentAngle = settings.value(QStringLiteral("currentAngle"), 0.0).toDouble();
        settings.endGroup();
        m_serialPorts.append(legacyEntry);
    } else {
        for (int i = 0; i < serialCount; ++i) {
            const QString prefix = QStringLiteral("port_%1/").arg(i);
            SerialPortEntry entry;
            entry.id = settings.value(prefix + QStringLiteral("id")).toString();
            entry.name = settings.value(prefix + QStringLiteral("name")).toString();
            entry.portName = settings.value(prefix + QStringLiteral("portName")).toString();
            entry.baudRate = settings.value(prefix + QStringLiteral("baudRate"), 9600).toInt();
            entry.dataBits = settings.value(prefix + QStringLiteral("dataBits"), 8).toInt();
            entry.parity = settings.value(prefix + QStringLiteral("parity"), QStringLiteral("none")).toString();
            entry.stopBits = settings.value(prefix + QStringLiteral("stopBits"), QStringLiteral("1")).toString();
            entry.flowControl = settings.value(prefix + QStringLiteral("flowControl"), QStringLiteral("none")).toString();
            entry.connectionEnabled = settings.value(prefix + QStringLiteral("connectionEnabled"), false).toBool();
            entry.currentAngle = settings.value(prefix + QStringLiteral("currentAngle"), 0.0).toDouble();
            if (entry.id.isEmpty())
                entry.id = SerialPortEntry::createDefault().id;
            if (!entry.name.isEmpty() && !entry.portName.isEmpty())
                m_serialPorts.append(entry);
        }
        settings.endGroup();
    }

    settings.beginGroup(QStringLiteral("SerialPorts"));
    m_selectedSerialIndex = -1;
    if (m_serialPorts.isEmpty())
        m_serialPorts.append(SerialPortEntry::createDefault());
    settings.endGroup();

    settings.beginGroup(QStringLiteral("PlcVariables"));
    m_plcVariables.clear();
    const int plcVarCount = settings.value(QStringLiteral("count"), 0).toInt();
    for (int i = 0; i < plcVarCount; ++i) {
        const QString prefix = QStringLiteral("var_%1/").arg(i);
        PlcVariableEntry entry;
        entry.id = settings.value(prefix + QStringLiteral("id")).toString();
        entry.name = settings.value(prefix + QStringLiteral("name")).toString();
        entry.dbNumber = settings.value(prefix + QStringLiteral("dbNumber"), 1).toInt();
        entry.offset = settings.value(prefix + QStringLiteral("offset"), 0).toInt();
        entry.byteSize = settings.value(prefix + QStringLiteral("byteSize"), 2).toInt();
        entry.dataType = plcDataTypeFromString(settings.value(prefix + QStringLiteral("dataType")).toString());
        if (entry.id.isEmpty())
            entry.id = PlcVariableEntry::createNew().id;
        if (!entry.name.isEmpty())
            m_plcVariables.append(entry);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("PlcVariables"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_plcVariables.size());
    for (int i = 0; i < m_plcVariables.size(); ++i) {
        const PlcVariableEntry &entry = m_plcVariables.at(i);
        const QString prefix = QStringLiteral("var_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("name"), entry.name);
        settings.setValue(prefix + QStringLiteral("dbNumber"), entry.dbNumber);
        settings.setValue(prefix + QStringLiteral("offset"), entry.offset);
        settings.setValue(prefix + QStringLiteral("byteSize"), entry.byteSize);
        settings.setValue(prefix + QStringLiteral("dataType"), plcDataTypeDisplayName(entry.dataType));
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("PlcFlowTriggers"));
    m_plcFlowTriggers.clear();
    const int triggerCount = settings.value(QStringLiteral("count"), 0).toInt();
    for (int i = 0; i < triggerCount; ++i) {
        const QString prefix = QStringLiteral("trigger_%1/").arg(i);
        PlcFlowTriggerEntry entry;
        entry.id = settings.value(prefix + QStringLiteral("id")).toString();
        entry.variableId = settings.value(prefix + QStringLiteral("variableId")).toString();
        entry.fromValue = settings.value(prefix + QStringLiteral("fromValue"), QStringLiteral("0")).toString();
        entry.toValue = settings.value(prefix + QStringLiteral("toValue"), QStringLiteral("1")).toString();
        entry.flowId = settings.value(prefix + QStringLiteral("flowId")).toString();
        entry.enabled = settings.value(prefix + QStringLiteral("enabled"), true).toBool();
        if (entry.id.isEmpty())
            entry.id = PlcFlowTriggerEntry::createNew().id;
        if (!entry.variableId.isEmpty() && !entry.flowId.isEmpty())
            m_plcFlowTriggers.append(entry);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("PlcFlowTriggers"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_plcFlowTriggers.size());
    for (int i = 0; i < m_plcFlowTriggers.size(); ++i) {
        const PlcFlowTriggerEntry &entry = m_plcFlowTriggers.at(i);
        const QString prefix = QStringLiteral("trigger_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("variableId"), entry.variableId);
        settings.setValue(prefix + QStringLiteral("fromValue"), entry.fromValue);
        settings.setValue(prefix + QStringLiteral("toValue"), entry.toValue);
        settings.setValue(prefix + QStringLiteral("flowId"), entry.flowId);
        settings.setValue(prefix + QStringLiteral("enabled"), entry.enabled);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("System"));
    if (settings.contains(QStringLiteral("layoutRows"))) {
        m_layoutRows = settings.value(QStringLiteral("layoutRows"), m_layoutRows).toInt();
        m_layoutCols = settings.value(QStringLiteral("layoutCols"), m_layoutCols).toInt();
    } else if (settings.contains(QStringLiteral("windowLayout"))) {
        const int legacyLayout = settings.value(QStringLiteral("windowLayout"), 0).toInt();
        switch (legacyLayout) {
        case 1:
            m_layoutRows = 1;
            m_layoutCols = 3;
            break;
        case 2:
            m_layoutRows = 2;
            m_layoutCols = 2;
            break;
        case 3:
            m_layoutRows = 2;
            m_layoutCols = 2;
            break;
        default:
            m_layoutRows = 3;
            m_layoutCols = 1;
            break;
        }
    }
    if (!isValidLayoutGrid(m_layoutRows, m_layoutCols)) {
        m_layoutRows = 1;
        m_layoutCols = 1;
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("VisionServers"));
    m_visionServers.clear();
    const int count = settings.value(QStringLiteral("count"), 0).toInt();
    const bool legacyGlobalEnabled = settings.value(QStringLiteral("connectionEnabled"), false).toBool();
    if (count <= 0) {
        m_visionServers.append(VisionServerEntry::createDefault());
    } else {
        for (int i = 0; i < count; ++i) {
            const QString prefix = QStringLiteral("server_%1/").arg(i);
            VisionServerEntry entry;
            entry.id = settings.value(prefix + QStringLiteral("id")).toString();
            entry.name = settings.value(prefix + QStringLiteral("name")).toString();
            entry.host = settings.value(prefix + QStringLiteral("host")).toString();
            entry.port = static_cast<quint16>(settings.value(prefix + QStringLiteral("port"), 8888).toUInt());
            entry.autoReconnect = settings.value(prefix + QStringLiteral("autoReconnect"), true).toBool();
            entry.connectionEnabled = settings.value(prefix + QStringLiteral("connectionEnabled"), false).toBool();
            if (entry.id.isEmpty())
                entry.id = VisionServerEntry::createDefault().id;
            if (!entry.name.isEmpty() && !entry.host.isEmpty())
                m_visionServers.append(entry);
        }
        if (m_visionServers.isEmpty())
            m_visionServers.append(VisionServerEntry::createDefault());
    }
    m_selectedServerIndex = -1;

    if (legacyGlobalEnabled) {
        bool anyEnabled = false;
        for (const VisionServerEntry &entry : m_visionServers) {
            if (entry.connectionEnabled) {
                anyEnabled = true;
                break;
            }
        }
        if (!anyEnabled && !m_visionServers.isEmpty())
            m_visionServers[0].connectionEnabled = true;
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("GlobalVariableGroups"));
    m_globalVariableGroups.clear();
    const int groupCount = settings.value(QStringLiteral("count"), 0).toInt();
    for (int i = 0; i < groupCount; ++i) {
        const QString prefix = QStringLiteral("group_%1/").arg(i);
        GlobalVariableGroup group;
        group.id = settings.value(prefix + QStringLiteral("id")).toString();
        group.name = settings.value(prefix + QStringLiteral("name")).toString();
        if (group.id.isEmpty())
            group.id = GlobalVariableGroup::createNew().id;
        if (!group.name.isEmpty())
            m_globalVariableGroups.append(group);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("GlobalVariables"));
    m_globalVariables.clear();
    const int globalVarCount = settings.value(QStringLiteral("count"), 0).toInt();
    for (int i = 0; i < globalVarCount; ++i) {
        const QString prefix = QStringLiteral("var_%1/").arg(i);
        GlobalVariableEntry entry;
        entry.id = settings.value(prefix + QStringLiteral("id")).toString();
        entry.groupId = settings.value(prefix + QStringLiteral("groupId")).toString();
        entry.name = settings.value(prefix + QStringLiteral("name")).toString();
        entry.dataType = globalVariableTypeFromString(settings.value(prefix + QStringLiteral("dataType")).toString());
        entry.value = settings.value(prefix + QStringLiteral("value"),
                                     defaultValueForGlobalVariableType(entry.dataType)).toString();
        entry.description = settings.value(prefix + QStringLiteral("description")).toString();
        if (entry.id.isEmpty())
            entry.id = GlobalVariableEntry::createNew(entry.groupId).id;
        if (!entry.name.isEmpty() && !entry.groupId.isEmpty())
            m_globalVariables.append(entry);
    }
    settings.endGroup();

    if (m_globalVariableGroups.isEmpty()) {
        GlobalVariableGroup defaultGroup;
        defaultGroup.id = QStringLiteral("default-global-group");
        defaultGroup.name = QStringLiteral("默认分组");
        m_globalVariableGroups.append(defaultGroup);
    }
}

void AppSettings::save()
{
    QSettings settings;
    settings.beginGroup(QStringLiteral("PLC"));
    settings.setValue(QStringLiteral("ip"), m_plcIp);
    settings.setValue(QStringLiteral("rack"), m_plcRack);
    settings.setValue(QStringLiteral("slot"), m_plcSlot);
    settings.setValue(QStringLiteral("dbNumber"), m_plcDbNumber);
    settings.setValue(QStringLiteral("pollIntervalMs"), m_plcPollIntervalMs);
    settings.setValue(QStringLiteral("connectionEnabled"), m_plcConnectionEnabled);
    settings.endGroup();

    settings.beginGroup(QStringLiteral("SerialPorts"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_serialPorts.size());
    for (int i = 0; i < m_serialPorts.size(); ++i) {
        const SerialPortEntry &entry = m_serialPorts.at(i);
        const QString prefix = QStringLiteral("port_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("name"), entry.name);
        settings.setValue(prefix + QStringLiteral("portName"), entry.portName);
        settings.setValue(prefix + QStringLiteral("baudRate"), entry.baudRate);
        settings.setValue(prefix + QStringLiteral("dataBits"), entry.dataBits);
        settings.setValue(prefix + QStringLiteral("parity"), entry.parity);
        settings.setValue(prefix + QStringLiteral("stopBits"), entry.stopBits);
        settings.setValue(prefix + QStringLiteral("flowControl"), entry.flowControl);
        settings.setValue(prefix + QStringLiteral("connectionEnabled"), entry.connectionEnabled);
        settings.setValue(prefix + QStringLiteral("currentAngle"), entry.currentAngle);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("PlcVariables"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_plcVariables.size());
    for (int i = 0; i < m_plcVariables.size(); ++i) {
        const PlcVariableEntry &entry = m_plcVariables.at(i);
        const QString prefix = QStringLiteral("var_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("name"), entry.name);
        settings.setValue(prefix + QStringLiteral("dbNumber"), entry.dbNumber);
        settings.setValue(prefix + QStringLiteral("offset"), entry.offset);
        settings.setValue(prefix + QStringLiteral("byteSize"), entry.byteSize);
        settings.setValue(prefix + QStringLiteral("dataType"), plcDataTypeDisplayName(entry.dataType));
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("PlcFlowTriggers"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_plcFlowTriggers.size());
    for (int i = 0; i < m_plcFlowTriggers.size(); ++i) {
        const PlcFlowTriggerEntry &entry = m_plcFlowTriggers.at(i);
        const QString prefix = QStringLiteral("trigger_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("variableId"), entry.variableId);
        settings.setValue(prefix + QStringLiteral("fromValue"), entry.fromValue);
        settings.setValue(prefix + QStringLiteral("toValue"), entry.toValue);
        settings.setValue(prefix + QStringLiteral("flowId"), entry.flowId);
        settings.setValue(prefix + QStringLiteral("enabled"), entry.enabled);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("System"));
    settings.setValue(QStringLiteral("layoutRows"), m_layoutRows);
    settings.setValue(QStringLiteral("layoutCols"), m_layoutCols);
    settings.endGroup();

    settings.beginGroup(QStringLiteral("VisionServers"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_visionServers.size());
    for (int i = 0; i < m_visionServers.size(); ++i) {
        const VisionServerEntry &entry = m_visionServers.at(i);
        const QString prefix = QStringLiteral("server_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("name"), entry.name);
        settings.setValue(prefix + QStringLiteral("host"), entry.host);
        settings.setValue(prefix + QStringLiteral("port"), entry.port);
        settings.setValue(prefix + QStringLiteral("autoReconnect"), entry.autoReconnect);
        settings.setValue(prefix + QStringLiteral("connectionEnabled"), entry.connectionEnabled);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("GlobalVariableGroups"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_globalVariableGroups.size());
    for (int i = 0; i < m_globalVariableGroups.size(); ++i) {
        const GlobalVariableGroup &group = m_globalVariableGroups.at(i);
        const QString prefix = QStringLiteral("group_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), group.id);
        settings.setValue(prefix + QStringLiteral("name"), group.name);
    }
    settings.endGroup();

    settings.beginGroup(QStringLiteral("GlobalVariables"));
    settings.remove(QString());
    settings.setValue(QStringLiteral("count"), m_globalVariables.size());
    for (int i = 0; i < m_globalVariables.size(); ++i) {
        const GlobalVariableEntry &entry = m_globalVariables.at(i);
        const QString prefix = QStringLiteral("var_%1/").arg(i);
        settings.setValue(prefix + QStringLiteral("id"), entry.id);
        settings.setValue(prefix + QStringLiteral("groupId"), entry.groupId);
        settings.setValue(prefix + QStringLiteral("name"), entry.name);
        settings.setValue(prefix + QStringLiteral("dataType"), globalVariableTypeDisplayName(entry.dataType));
        settings.setValue(prefix + QStringLiteral("value"), entry.value);
        settings.setValue(prefix + QStringLiteral("description"), entry.description);
    }
    settings.endGroup();
}
