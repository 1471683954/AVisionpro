#ifndef VISIONVARIABLEFETCHER_H
#define VISIONVARIABLEFETCHER_H

#include <QString>
#include <QVector>

class VisionClient;

struct VisionVariableInfo {
    QString name;
    QString type;
    QString transferType;
};

class VisionVariableFetcher
{
public:
    static bool fetchMatVariables(VisionClient *client,
                                  QVector<VisionVariableInfo> *variables,
                                  QString *errorMessage,
                                  int timeoutMs = 60000);

    static bool fetchMatVariables(const QString &host, quint16 port,
                                  QVector<VisionVariableInfo> *variables,
                                  QString *errorMessage,
                                  int timeoutMs = 60000);

    static bool fetchVariables(VisionClient *client,
                               QVector<VisionVariableInfo> *variables,
                               QString *errorMessage,
                               const QString &transferTypeFilter = QString(),
                               int timeoutMs = 60000);

    static bool fetchVariables(const QString &host, quint16 port,
                               QVector<VisionVariableInfo> *variables,
                               QString *errorMessage,
                               const QString &transferTypeFilter = QString(),
                               int timeoutMs = 60000);

    static bool isMatLikeType(const QString &type);
};

#endif // VISIONVARIABLEFETCHER_H
