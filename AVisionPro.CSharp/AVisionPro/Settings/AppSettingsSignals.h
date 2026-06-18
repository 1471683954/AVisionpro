#ifndef APPSETTINGSSIGNALS_H
#define APPSETTINGSSIGNALS_H

#include <QObject>
#include <QString>

class AppSettingsSignals : public QObject
{
    Q_OBJECT

public:
    static AppSettingsSignals *instance();

signals:
    void motorCurrentAngleChanged(const QString &portId, double degrees);
    void globalVariablesChanged();

private:
    explicit AppSettingsSignals(QObject *parent = nullptr);
};

#endif // APPSETTINGSSIGNALS_H
