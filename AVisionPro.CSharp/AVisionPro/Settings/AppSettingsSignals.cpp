#include "Settings/AppSettingsSignals.h"

AppSettingsSignals *AppSettingsSignals::instance()
{
    static AppSettingsSignals s_instance;
    return &s_instance;
}

AppSettingsSignals::AppSettingsSignals(QObject *parent)
    : QObject(parent)
{
}
