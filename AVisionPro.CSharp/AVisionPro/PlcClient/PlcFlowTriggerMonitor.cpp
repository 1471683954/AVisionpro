#include "PlcFlowTriggerMonitor.h"
#include "PlcClient.h"
#include "Settings/AppSettings.h"
#include "Settings/FlowStore.h"
#include "Settings/PlcFlowTriggerEntry.h"
#include "Settings/PlcVariableEntry.h"

#include <QtGlobal>

namespace {

QString normalizeTriggerValue(const QString &raw)
{
    const QString trimmed = raw.trimmed();
    if (trimmed.isEmpty())
        return trimmed;

    const QString lower = trimmed.toLower();
    if (lower == QStringLiteral("true") || lower == QStringLiteral("on")
        || lower == QStringLiteral("yes"))
        return QStringLiteral("1");
    if (lower == QStringLiteral("false") || lower == QStringLiteral("off")
        || lower == QStringLiteral("no"))
        return QStringLiteral("0");

    bool ok = false;
    const int asInt = trimmed.toInt(&ok);
    if (ok)
        return QString::number(asInt);

    const double asDouble = trimmed.toDouble(&ok);
    if (ok) {
        if (qFuzzyCompare(asDouble, static_cast<int>(asDouble)))
            return QString::number(static_cast<int>(asDouble));
        return QString::number(asDouble, 'g', 15);
    }

    return lower;
}

bool triggerValuesEqual(const QString &a, const QString &b)
{
    return normalizeTriggerValue(a) == normalizeTriggerValue(b);
}

} // namespace

PlcFlowTriggerMonitor *PlcFlowTriggerMonitor::instance()
{
    static PlcFlowTriggerMonitor s_instance;
    return &s_instance;
}

PlcFlowTriggerMonitor::PlcFlowTriggerMonitor(QObject *parent)
    : QObject(parent)
    , m_hasInitialValues(false)
{
    m_timer.setSingleShot(false);
    connect(&m_timer, &QTimer::timeout, this, &PlcFlowTriggerMonitor::onPoll);
    connect(PlcClient::instance(), &PlcClient::connectionChanged, this, [this](bool connected) {
        if (connected) {
            reloadConfig();
            start();
        } else {
            stop();
        }
    });
}

void PlcFlowTriggerMonitor::start()
{
    if (!PlcClient::instance()->isConnected())
        return;
    reloadConfig();
    const int interval = AppSettings::instance()->plcPollIntervalMs();
    m_timer.start(qMax(100, interval));
}

void PlcFlowTriggerMonitor::stop()
{
    m_timer.stop();
    m_lastValues.clear();
    m_hasInitialValues = false;
}

void PlcFlowTriggerMonitor::reloadConfig()
{
    m_lastValues.clear();
    m_hasInitialValues = false;
    if (!PlcClient::instance()->isConnected())
        return;

    const int interval = qMax(100, AppSettings::instance()->plcPollIntervalMs());
    if (m_timer.isActive())
        m_timer.start(interval);
}

void PlcFlowTriggerMonitor::onPoll()
{
    if (!PlcClient::instance()->isConnected())
        return;

    const AppSettings *settings = AppSettings::instance();
    const QVector<PlcVariableEntry> variables = settings->plcVariables();
    const QVector<PlcFlowTriggerEntry> triggers = settings->plcFlowTriggers();
    if (triggers.isEmpty())
        return;

    QHash<QString, PlcVariableEntry> variableMap;
    for (const PlcVariableEntry &entry : variables)
        variableMap.insert(entry.id, entry);

    QHash<QString, QString> currentValues;
    for (const PlcFlowTriggerEntry &trigger : triggers) {
        if (!trigger.enabled)
            continue;
        if (currentValues.contains(trigger.variableId))
            continue;

        const PlcVariableEntry entry = variableMap.value(trigger.variableId);
        if (entry.id.isEmpty())
            continue;

        QString value;
        if (PlcClient::instance()->readVariable(entry, &value, nullptr))
            currentValues.insert(trigger.variableId, value);
    }

    if (!m_hasInitialValues) {
        m_lastValues = currentValues;
        m_hasInitialValues = true;
        return;
    }

    for (const PlcFlowTriggerEntry &trigger : triggers) {
        if (!trigger.enabled)
            continue;

        if (!currentValues.contains(trigger.variableId))
            continue;

        const QString previous = m_lastValues.value(trigger.variableId);
        const QString current = currentValues.value(trigger.variableId);

        if (triggerValuesEqual(previous, trigger.fromValue)
            && triggerValuesEqual(current, trigger.toValue)) {
            const PlcVariableEntry entry = variableMap.value(trigger.variableId);
            const QString flowName = FlowStore::flowNameById(trigger.flowId);
            emit flowTriggered(trigger.flowId, flowName, entry.name, trigger.fromValue, trigger.toValue);
        }
    }

    for (auto it = currentValues.constBegin(); it != currentValues.constEnd(); ++it)
        m_lastValues[it.key()] = it.value();
}
