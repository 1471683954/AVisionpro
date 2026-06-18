#include "VisionVariableFetcher.h"
#include "VisionClient.h"

#include <QElapsedTimer>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QSet>
#include <QTcpSocket>
#include <QUuid>

namespace {

constexpr int kVarListTimeoutMs = 60000;

QString normalizeTransferType(const QString &raw)
{
    const QString t = raw.trimmed().toLower();
    if (t.isEmpty())
        return QString();
    if (t == QStringLiteral("input") || t == QStringLiteral("输入") || t == QStringLiteral("in")
        || t == QStringLiteral("i") || t == QStringLiteral("write") || t == QStringLiteral("writable")
        || t == QStringLiteral("writeable") || t == QStringLiteral("可写") || t == QStringLiteral("写入"))
        return QStringLiteral("input");
    if (t == QStringLiteral("output") || t == QStringLiteral("输出") || t == QStringLiteral("out")
        || t == QStringLiteral("o") || t == QStringLiteral("read") || t == QStringLiteral("readable")
        || t == QStringLiteral("可读") || t == QStringLiteral("读取"))
        return QStringLiteral("output");
    if (t == QStringLiteral("none") || t == QStringLiteral("无") || t == QStringLiteral("null")
        || t == QStringLiteral("0") || t == QStringLiteral("n/a"))
        return QStringLiteral("none");
    return t;
}

QString normalizeTransferTypeValue(const QJsonValue &value)
{
    if (value.isBool()) {
        if (value.toBool())
            return QStringLiteral("input");
        return QStringLiteral("none");
    }

    if (value.isDouble()) {
        const int code = value.toInt();
        switch (code) {
        case 0:
            return QStringLiteral("none");
        case 1:
            return QStringLiteral("input");
        case 2:
            return QStringLiteral("output");
        default:
            return QString::number(code);
        }
    }

    if (value.isString()) {
        const QString text = value.toString().trimmed();
        if (text == QStringLiteral("1"))
            return QStringLiteral("input");
        if (text == QStringLiteral("2"))
            return QStringLiteral("output");
        if (text == QStringLiteral("0"))
            return QStringLiteral("none");
        return normalizeTransferType(text);
    }

    return QString();
}

QString transferTypeFromObject(const QJsonObject &obj)
{
    static const QStringList keys = {
        QStringLiteral("transfer_type"),
        QStringLiteral("transferType"),
        QStringLiteral("io_type"),
        QStringLiteral("ioType"),
        QStringLiteral("direction"),
        QStringLiteral("access"),
        QStringLiteral("access_type"),
        QStringLiteral("accessType"),
    };

    for (const QString &key : keys) {
        if (!obj.contains(key))
            continue;
        const QString normalized = normalizeTransferTypeValue(obj.value(key));
        if (!normalized.isEmpty())
            return normalized;
    }

    if (obj.value(QStringLiteral("writable")).toBool() || obj.value(QStringLiteral("can_write")).toBool())
        return QStringLiteral("input");
    if (obj.value(QStringLiteral("readable")).toBool() || obj.value(QStringLiteral("can_read")).toBool())
        return QStringLiteral("output");

    return QString();
}

QString variableNameFromObject(const QJsonObject &obj)
{
    QString name = obj.value(QStringLiteral("name")).toString().trimmed();
    if (name.isEmpty())
        name = obj.value(QStringLiteral("var_name")).toString().trimmed();
    return name;
}

QString rawTransferTypeLabel(const QJsonObject &obj)
{
    static const QStringList keys = {
        QStringLiteral("transfer_type"),
        QStringLiteral("transferType"),
        QStringLiteral("io_type"),
        QStringLiteral("ioType"),
        QStringLiteral("direction"),
    };

    for (const QString &key : keys) {
        if (!obj.contains(key))
            continue;
        const QJsonValue value = obj.value(key);
        if (value.isString())
            return value.toString();
        if (value.isDouble())
            return QString::number(value.toInt());
        if (value.isBool())
            return value.toBool() ? QStringLiteral("true") : QStringLiteral("false");
    }
    return QStringLiteral("未提供");
}

QString collectTransferTypeSummary(const QJsonArray &array)
{
    QSet<QString> labels;
    for (const QJsonValue &value : array) {
        const QJsonObject obj = value.toObject();
        const QString name = variableNameFromObject(obj);
        const QString raw = rawTransferTypeLabel(obj);
        const QString normalized = transferTypeFromObject(obj);
        const QString label = normalized.isEmpty()
                                  ? QStringLiteral("%1:%2").arg(name, raw)
                                  : QStringLiteral("%1:%2(%3)").arg(name, raw, normalized);
        labels.insert(label);
    }
    return QStringList(labels.values()).join(QStringLiteral(", "));
}

bool responseSucceeded(const QJsonObject &response)
{
    if (response.contains(QStringLiteral("success")))
        return response.value(QStringLiteral("success")).toBool();
    return response.contains(QStringLiteral("variables"));
}

bool parseVariableListResponse(const QJsonObject &response,
                               const QString &transferTypeFilter,
                               QVector<VisionVariableInfo> *variables,
                               QString *errorMessage)
{
    if (!variables) {
        if (errorMessage)
            *errorMessage = QStringLiteral("内部错误");
        return false;
    }
    variables->clear();

    if (!responseSucceeded(response)) {
        if (errorMessage)
            *errorMessage = response.value(QStringLiteral("error")).toString(QStringLiteral("get_var_list 失败"));
        return false;
    }

    const QString filter = normalizeTransferType(transferTypeFilter);
    const QJsonArray array = response.value(QStringLiteral("variables")).toArray();
    bool allTransferTypesUnknown = !array.isEmpty();

    for (const QJsonValue &value : array) {
        const QJsonObject obj = value.toObject();
        const QString transferType = transferTypeFromObject(obj);
        if (!transferType.isEmpty())
            allTransferTypesUnknown = false;

        if (!filter.isEmpty() && filter != QStringLiteral("none") && transferType != filter)
            continue;

        VisionVariableInfo info;
        info.name = variableNameFromObject(obj);
        info.type = obj.value(QStringLiteral("type")).toString();
        info.transferType = transferType;
        if (!info.name.isEmpty())
            variables->append(info);
    }

    if (variables->isEmpty() && !filter.isEmpty() && allTransferTypesUnknown) {
        for (const QJsonValue &value : array) {
            const QJsonObject obj = value.toObject();
            VisionVariableInfo info;
            info.name = variableNameFromObject(obj);
            info.type = obj.value(QStringLiteral("type")).toString();
            info.transferType = transferTypeFromObject(obj);
            if (!info.name.isEmpty())
                variables->append(info);
        }
    }

    if (variables->isEmpty()) {
        if (errorMessage) {
            if (!array.isEmpty() && !filter.isEmpty()) {
                *errorMessage = QStringLiteral("共 %1 个变量，但没有传输类型为「%2」的变量。实际：%3")
                                      .arg(array.size())
                                      .arg(filter)
                                      .arg(collectTransferTypeSummary(array));
            } else if (filter == QStringLiteral("output")) {
                *errorMessage = QStringLiteral("未找到可读取的输出类型变量");
            } else if (filter == QStringLiteral("input")) {
                *errorMessage = QStringLiteral("未找到可写入的输入类型变量");
            } else {
                *errorMessage = QStringLiteral("未找到视觉变量");
            }
        }
        return false;
    }
    return true;
}

bool tryExtractMatchingResponse(QByteArray *buffer,
                                const QString &requestId,
                                const QString &expectedCommand,
                                QJsonObject *response)
{
    int newlinePos = -1;
    while ((newlinePos = buffer->indexOf('\n')) != -1) {
        QByteArray line = buffer->left(newlinePos).trimmed();
        buffer->remove(0, newlinePos + 1);
        if (line.isEmpty())
            continue;

        QJsonParseError parseError;
        const QJsonDocument doc = QJsonDocument::fromJson(line, &parseError);
        if (parseError.error != QJsonParseError::NoError || !doc.isObject())
            continue;

        const QJsonObject obj = doc.object();
        if (obj.value(QStringLiteral("request_id")).toString() != requestId)
            continue;

        const QString command = obj.value(QStringLiteral("command")).toString();
        if (!expectedCommand.isEmpty() && !command.isEmpty() && command != expectedCommand)
            continue;

        if (response)
            *response = obj;
        return true;
    }
    return false;
}

bool tryParseBufferAsResponse(const QByteArray &buffer,
                              const QString &requestId,
                              const QString &expectedCommand,
                              QJsonObject *response)
{
    const QByteArray line = buffer.trimmed();
    if (line.isEmpty())
        return false;

    QJsonParseError parseError;
    const QJsonDocument doc = QJsonDocument::fromJson(line, &parseError);
    if (parseError.error != QJsonParseError::NoError || !doc.isObject())
        return false;

    const QJsonObject obj = doc.object();
    if (obj.value(QStringLiteral("request_id")).toString() != requestId)
        return false;

    const QString command = obj.value(QStringLiteral("command")).toString();
    if (!expectedCommand.isEmpty() && !command.isEmpty() && command != expectedCommand)
        return false;

    if (response)
        *response = obj;
    return true;
}

bool fetchVariablesViaSocket(const QString &host, quint16 port,
                             QVector<VisionVariableInfo> *variables,
                             QString *errorMessage,
                             const QString &transferTypeFilter,
                             int timeoutMs)
{
    QTcpSocket socket;
    socket.connectToHost(host, port);

    if (!socket.waitForConnected(qMin(timeoutMs, 8000))) {
        if (errorMessage)
            *errorMessage = QStringLiteral("连接视觉服务器失败: %1").arg(socket.errorString());
        return false;
    }

    const QString requestId = QUuid::createUuid().toString(QUuid::WithoutBraces);
    QJsonObject request;
    request[QStringLiteral("command")] = QStringLiteral("get_var_list");
    request[QStringLiteral("request_id")] = requestId;

    QByteArray payload = QJsonDocument(request).toJson(QJsonDocument::Compact);
    payload.append('\n');
    if (socket.write(payload) != payload.size() || !socket.waitForBytesWritten(5000)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("发送 get_var_list 失败");
        return false;
    }

    QByteArray buffer;
    QElapsedTimer timer;
    timer.start();
    QJsonObject response;
    bool received = false;

    while (timer.elapsed() < timeoutMs) {
        if (tryExtractMatchingResponse(&buffer, requestId, QStringLiteral("get_var_list"), &response)) {
            received = true;
            break;
        }

        if (socket.state() != QAbstractSocket::ConnectedState) {
            if (tryParseBufferAsResponse(buffer, requestId, QStringLiteral("get_var_list"), &response))
                received = true;
            break;
        }

        const int remaining = timeoutMs - static_cast<int>(timer.elapsed());
        if (remaining <= 0)
            break;

        if (!socket.waitForReadyRead(qMax(100, remaining)))
            continue;

        buffer.append(socket.readAll());
    }

    if (!received && tryExtractMatchingResponse(&buffer, requestId, QStringLiteral("get_var_list"), &response))
        received = true;
    if (!received && tryParseBufferAsResponse(buffer, requestId, QStringLiteral("get_var_list"), &response))
        received = true;

    socket.disconnectFromHost();

    if (!received) {
        if (errorMessage)
            *errorMessage = QStringLiteral("读取变量列表超时，请确认端口 %1 是否正确").arg(port);
        return false;
    }

    return parseVariableListResponse(response, transferTypeFilter, variables, errorMessage);
}

bool fetchVariablesViaClient(VisionClient *client,
                             QVector<VisionVariableInfo> *variables,
                             QString *errorMessage,
                             const QString &transferTypeFilter,
                             int timeoutMs)
{
    if (!client || !client->isConnected()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("视觉服务器未连接，请先在设置中连接");
        return false;
    }

    QJsonObject response;
    if (!client->sendCommandSync(QStringLiteral("get_var_list"), &response, QJsonObject(), timeoutMs)) {
        if (errorMessage) {
            const QString lastError = client->getLastError();
            if (lastError.isEmpty())
                *errorMessage = QStringLiteral("读取变量列表超时");
            else
                *errorMessage = lastError;
        }
        return false;
    }

    return parseVariableListResponse(response, transferTypeFilter, variables, errorMessage);
}

} // namespace

bool VisionVariableFetcher::isMatLikeType(const QString &type)
{
    const QString t = type.trimmed().toLower();
    return t == QStringLiteral("mat")
        || t == QStringLiteral("image")
        || t == QStringLiteral("img")
        || t.contains(QStringLiteral("mat"));
}

bool VisionVariableFetcher::fetchVariables(VisionClient *client,
                                           QVector<VisionVariableInfo> *variables,
                                           QString *errorMessage,
                                           const QString &transferTypeFilter,
                                           int timeoutMs)
{
    return fetchVariablesViaClient(client, variables, errorMessage, transferTypeFilter,
                                   timeoutMs > 0 ? timeoutMs : kVarListTimeoutMs);
}

bool VisionVariableFetcher::fetchVariables(const QString &host, quint16 port,
                                           QVector<VisionVariableInfo> *variables,
                                           QString *errorMessage,
                                           const QString &transferTypeFilter,
                                           int timeoutMs)
{
    return fetchVariablesViaSocket(host, port, variables, errorMessage, transferTypeFilter,
                                   timeoutMs > 0 ? timeoutMs : kVarListTimeoutMs);
}

bool VisionVariableFetcher::fetchMatVariables(VisionClient *client,
                                              QVector<VisionVariableInfo> *variables,
                                              QString *errorMessage,
                                              int timeoutMs)
{
    QVector<VisionVariableInfo> allVariables;
    const int effectiveTimeout = timeoutMs > 0 ? timeoutMs : kVarListTimeoutMs;
    if (!fetchVariablesViaClient(client, &allVariables, errorMessage, QString(), effectiveTimeout))
        return false;

    variables->clear();
    for (const VisionVariableInfo &info : allVariables) {
        if (!isMatLikeType(info.type))
            continue;
        variables->append(info);
    }

    if (variables->isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("未找到 mat/image 类型变量（共 %1 个变量）").arg(allVariables.size());
        return false;
    }
    return true;
}

bool VisionVariableFetcher::fetchMatVariables(const QString &host, quint16 port,
                                              QVector<VisionVariableInfo> *variables,
                                              QString *errorMessage,
                                              int timeoutMs)
{
    QVector<VisionVariableInfo> allVariables;
    const int effectiveTimeout = timeoutMs > 0 ? timeoutMs : kVarListTimeoutMs;
    if (!fetchVariablesViaSocket(host, port, &allVariables, errorMessage, QString(), effectiveTimeout))
        return false;

    variables->clear();
    for (const VisionVariableInfo &info : allVariables) {
        if (!isMatLikeType(info.type))
            continue;
        variables->append(info);
    }

    if (variables->isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("未找到 mat/image 类型变量（共 %1 个变量）").arg(allVariables.size());
        return false;
    }
    return true;
}
