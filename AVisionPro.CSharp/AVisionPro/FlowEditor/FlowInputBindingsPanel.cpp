#include "FlowInputBindingsPanel.h"
#include "FlowNodeItem.h"
#include "FlowNodeTypes.h"
#include "FlowScene.h"
#include "Settings/AppSettings.h"

#include <QComboBox>
#include <QDoubleSpinBox>
#include <QFormLayout>
#include <QLabel>
#include <QLineEdit>
#include <QSet>
#include <QSignalBlocker>
#include <QSpinBox>
#include <QStackedWidget>

namespace {

GlobalVariableType globalTypeFromPortType(FlowPortValueType type)
{
    switch (type) {
    case FlowPortValueType::Bool:
        return GlobalVariableType::Bool;
    case FlowPortValueType::Int:
        return GlobalVariableType::Int;
    case FlowPortValueType::Float:
        return GlobalVariableType::Float;
    default:
        return GlobalVariableType::String;
    }
}

QString bindingModeLabel(FlowInputBindMode mode)
{
    switch (mode) {
    case FlowInputBindMode::Upstream:
        return QStringLiteral("上游输出");
    case FlowInputBindMode::Global:
        return QStringLiteral("全局变量");
    default:
        return QStringLiteral("固定值");
    }
}

} // namespace

FlowInputBindingsPanel::FlowInputBindingsPanel(FlowNodeType type, FlowScene *scene, FlowNodeItem *node,
                                               QWidget *parent)
    : QWidget(parent)
    , m_type(type)
    , m_scene(scene)
    , m_node(node)
    , m_layout(new QFormLayout(this))
{
    m_layout->setContentsMargins(0, 0, 0, 0);
    buildEditors();
}

void FlowInputBindingsPanel::buildEditors()
{
    const QVector<FlowInputPortDef> ports = bindableInputPorts(m_type);
    if (ports.isEmpty())
        return;

    auto *hint = new QLabel(
        QStringLiteral("输入可绑定为固定值、上游前节点输出或全局变量（类型须一致）"), this);
    hint->setWordWrap(true);
    hint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));
    m_layout->addRow(hint);

    for (const FlowInputPortDef &port : ports) {
        BindingEditor editor;
        editor.port = port;

        editor.modeCombo = new QComboBox(this);
        editor.modeCombo->addItem(bindingModeLabel(FlowInputBindMode::Fixed),
                                  inputBindModeToString(FlowInputBindMode::Fixed));
        editor.modeCombo->addItem(bindingModeLabel(FlowInputBindMode::Upstream),
                                  inputBindModeToString(FlowInputBindMode::Upstream));
        editor.modeCombo->addItem(bindingModeLabel(FlowInputBindMode::Global),
                                  inputBindModeToString(FlowInputBindMode::Global));

        editor.stack = new QStackedWidget(this);

        editor.fixedEdit = new QLineEdit(editor.stack);
        switch (port.valueType) {
        case FlowPortValueType::Int: {
            auto *spin = new QSpinBox(editor.stack);
            spin->setRange(0, 600000);
            spin->setSuffix(QStringLiteral(" ms"));
            editor.stack->addWidget(spin);
            editor.fixedEdit = nullptr;
            break;
        }
        case FlowPortValueType::Float: {
            auto *spin = new QDoubleSpinBox(editor.stack);
            spin->setRange(-99999.0, 99999.0);
            spin->setDecimals(3);
            spin->setSuffix(QStringLiteral(" °"));
            editor.stack->addWidget(spin);
            editor.fixedEdit = nullptr;
            break;
        }
        default:
            editor.stack->addWidget(editor.fixedEdit);
            break;
        }

        auto *upstreamPage = new QWidget(editor.stack);
        auto *upstreamLayout = new QFormLayout(upstreamPage);
        upstreamLayout->setContentsMargins(0, 0, 0, 0);
        editor.upstreamNodeCombo = new QComboBox(upstreamPage);
        editor.upstreamOutputCombo = new QComboBox(upstreamPage);
        upstreamLayout->addRow(QStringLiteral("前节点:"), editor.upstreamNodeCombo);
        upstreamLayout->addRow(QStringLiteral("输出键:"), editor.upstreamOutputCombo);
        editor.stack->addWidget(upstreamPage);

        auto *globalPage = new QWidget(editor.stack);
        auto *globalLayout = new QFormLayout(globalPage);
        globalLayout->setContentsMargins(0, 0, 0, 0);
        editor.globalVarCombo = new QComboBox(globalPage);
        globalLayout->addRow(QStringLiteral("变量:"), editor.globalVarCombo);
        editor.stack->addWidget(globalPage);

        const QString typeHint = QStringLiteral(" (%1)").arg(flowPortValueTypeName(port.valueType));
        m_layout->addRow(port.label + typeHint + QStringLiteral(":"), editor.modeCombo);
        m_layout->addRow(QString(), editor.stack);

        connect(editor.modeCombo, QOverload<int>::of(&QComboBox::currentIndexChanged),
                this, &FlowInputBindingsPanel::onModeChanged);
        connect(editor.upstreamNodeCombo, QOverload<int>::of(&QComboBox::currentIndexChanged),
                this, &FlowInputBindingsPanel::onUpstreamNodeChanged);

        m_editors.append(editor);
    }
}

QVector<FlowNodeItem *> FlowInputBindingsPanel::predecessorNodes() const
{
    QVector<FlowNodeItem *> result;
    if (!m_scene || !m_node)
        return result;

    QSet<QString> visited;
    QVector<FlowNodeItem *> queue = m_scene->predecessorNodes(m_node);
    while (!queue.isEmpty()) {
        FlowNodeItem *node = queue.takeFirst();
        if (!node || visited.contains(node->nodeId()))
            continue;
        visited.insert(node->nodeId());
        result.append(node);

        for (FlowNodeItem *pred : m_scene->predecessorNodes(node)) {
            if (!visited.contains(pred->nodeId()))
                queue.append(pred);
        }
    }
    return result;
}

void FlowInputBindingsPanel::populateGlobalVarCombo(QComboBox *combo, FlowPortValueType type,
                                                    const QString &selectedId)
{
    if (!combo)
        return;

    QSignalBlocker blocker(combo);
    combo->clear();
    combo->addItem(QStringLiteral("（请选择全局变量）"), QString());

    for (const GlobalVariableEntry &entry : AppSettings::instance()->globalVariables()) {
        if (flowPortValueTypeFromGlobal(entry.dataType) != type)
            continue;
        QString label = QStringLiteral("%1 = %2").arg(entry.name, entry.value);
        combo->addItem(label, entry.id);
    }

    const int index = combo->findData(selectedId);
    combo->setCurrentIndex(index >= 0 ? index : 0);
}

void FlowInputBindingsPanel::populateUpstreamNodeCombo(QComboBox *combo, const QString &selectedId)
{
    if (!combo)
        return;

    QSignalBlocker blocker(combo);
    combo->clear();
    combo->addItem(QStringLiteral("（请选择前节点）"), QString());

    QSet<QString> added;
    for (FlowNodeItem *node : predecessorNodes()) {
        if (!flowNodeProducesOutput(node->nodeType()))
            continue;
        added.insert(node->nodeId());
        const QString label = QStringLiteral("%1 · %2")
                                  .arg(flowNodeTypeName(node->nodeType()), node->title());
        combo->addItem(label, node->nodeId());
    }

    if (!selectedId.isEmpty() && !added.contains(selectedId) && m_scene) {
        if (FlowNodeItem *saved = m_scene->nodeById(selectedId)) {
            const QString label = QStringLiteral("%1 · %2 (已断开)")
                                      .arg(flowNodeTypeName(saved->nodeType()), saved->title());
            combo->addItem(label, selectedId);
        }
    }

    const int index = combo->findData(selectedId);
    combo->setCurrentIndex(index >= 0 ? index : 0);
}

void FlowInputBindingsPanel::refreshUpstreamOutputKeys(QComboBox *outputCombo, const QString &sourceNodeId,
                                                         FlowPortValueType expectedType)
{
    if (!outputCombo)
        return;

    QSignalBlocker blocker(outputCombo);
    outputCombo->clear();
    outputCombo->addItem(QStringLiteral("（请选择输出）"), QString());

    if (sourceNodeId.isEmpty() || !m_scene)
        return;

    FlowNodeItem *sourceNode = m_scene->nodeById(sourceNodeId);
    if (!sourceNode)
        return;

    for (const FlowOutputPortDef &port : outputPortsForNodeType(sourceNode->nodeType())) {
        if (!flowPortValueTypesCompatible(expectedType, port.valueType))
            continue;
        const QString label = QStringLiteral("%1 (%2)").arg(port.label, port.key);
        outputCombo->addItem(label, port.key);
    }
}

FlowInputBindingsPanel::BindingEditor *FlowInputBindingsPanel::editorForPort(const QString &key)
{
    for (BindingEditor &editor : m_editors) {
        if (editor.port.key == key)
            return &editor;
    }
    return nullptr;
}

void FlowInputBindingsPanel::loadFromConfig(const QJsonObject &config)
{
    QJsonObject working = config;
    migrateLegacyInputBindings(m_type, &working);

    for (BindingEditor &editor : m_editors) {
        const QJsonObject binding = inputBindingForKey(working, editor.port.key);
        const FlowInputBindMode mode = binding.isEmpty()
                                           ? FlowInputBindMode::Fixed
                                           : inputBindModeFromString(binding.value(QStringLiteral("mode")).toString());

        const int modeIndex = editor.modeCombo->findData(inputBindModeToString(mode));
        editor.modeCombo->setCurrentIndex(modeIndex >= 0 ? modeIndex : 0);

        if (mode == FlowInputBindMode::Fixed) {
            const QString fixedValue = binding.isEmpty()
                                           ? legacyFixedValue(working, editor.port.key)
                                           : binding.value(QStringLiteral("fixedValue")).toVariant().toString();
            if (editor.fixedEdit) {
                editor.fixedEdit->setText(fixedValue);
            } else if (editor.port.valueType == FlowPortValueType::Int) {
                if (auto *spin = editor.stack->widget(0)->findChild<QSpinBox *>())
                    spin->setValue(fixedValue.toInt());
            } else if (editor.port.valueType == FlowPortValueType::Float) {
                if (auto *spin = editor.stack->widget(0)->findChild<QDoubleSpinBox *>())
                    spin->setValue(fixedValue.toDouble());
            }
        } else if (mode == FlowInputBindMode::Upstream) {
            const QString sourceId = binding.value(QStringLiteral("sourceNodeId")).toString();
            const QString outputKey = binding.value(QStringLiteral("outputKey")).toString(QStringLiteral("value"));
            populateUpstreamNodeCombo(editor.upstreamNodeCombo, sourceId);
            refreshUpstreamOutputKeys(editor.upstreamOutputCombo, sourceId, editor.port.valueType);
            const int outputIndex = editor.upstreamOutputCombo->findData(outputKey);
            if (outputIndex >= 0)
                editor.upstreamOutputCombo->setCurrentIndex(outputIndex);
        } else {
            populateGlobalVarCombo(editor.globalVarCombo, editor.port.valueType,
                                   binding.value(QStringLiteral("globalVarId")).toString());
        }

        editor.stack->setCurrentIndex(static_cast<int>(mode));
    }
}

QString FlowInputBindingsPanel::legacyFixedValue(const QJsonObject &config, const QString &key) const
{
    if (key == QStringLiteral("value"))
        return config.value(QStringLiteral("value")).toString();
    if (key == QStringLiteral("angle"))
        return QString::number(config.value(QStringLiteral("angle")).toDouble(0.0));
    if (key == QStringLiteral("delayMs"))
        return QString::number(config.value(QStringLiteral("delayMs")).toInt(500));
    return QString();
}

void FlowInputBindingsPanel::onModeChanged()
{
    auto *combo = qobject_cast<QComboBox *>(sender());
    if (!combo)
        return;

    for (BindingEditor &editor : m_editors) {
        if (editor.modeCombo != combo)
            continue;

        const FlowInputBindMode mode = inputBindModeFromString(combo->currentData().toString());
        editor.stack->setCurrentIndex(static_cast<int>(mode));

        if (mode == FlowInputBindMode::Global)
            populateGlobalVarCombo(editor.globalVarCombo, editor.port.valueType, QString());
        else if (mode == FlowInputBindMode::Upstream) {
            populateUpstreamNodeCombo(editor.upstreamNodeCombo, QString());
            refreshUpstreamOutputKeys(editor.upstreamOutputCombo, QString(), editor.port.valueType);
        }
        break;
    }
}

void FlowInputBindingsPanel::onUpstreamNodeChanged()
{
    auto *combo = qobject_cast<QComboBox *>(sender());
    if (!combo)
        return;

    for (BindingEditor &editor : m_editors) {
        if (editor.upstreamNodeCombo != combo)
            continue;
        refreshUpstreamOutputKeys(editor.upstreamOutputCombo, combo->currentData().toString(),
                                  editor.port.valueType);
        break;
    }
}

QString FlowInputBindingsPanel::readFixedValue(const BindingEditor &editor) const
{
    if (editor.fixedEdit)
        return editor.fixedEdit->text().trimmed();

    if (editor.port.valueType == FlowPortValueType::Int) {
        if (const auto *spin = editor.stack->widget(0)->findChild<const QSpinBox *>())
            return QString::number(spin->value());
    } else if (editor.port.valueType == FlowPortValueType::Float) {
        if (const auto *spin = editor.stack->widget(0)->findChild<const QDoubleSpinBox *>())
            return QString::number(spin->value(), 'g', 15);
    }
    return QString();
}

void FlowInputBindingsPanel::saveToConfig(QJsonObject *config) const
{
    if (!config)
        return;

    for (const BindingEditor &editor : m_editors) {
        const FlowInputBindMode mode = inputBindModeFromString(editor.modeCombo->currentData().toString());
        QJsonObject binding;

        if (mode == FlowInputBindMode::Fixed) {
            binding = makeFixedInputBinding(readFixedValue(editor));
        } else if (mode == FlowInputBindMode::Upstream) {
            binding = makeUpstreamInputBinding(editor.upstreamNodeCombo->currentData().toString(),
                                               editor.upstreamOutputCombo->currentData().toString());
        } else {
            binding = makeGlobalInputBinding(editor.globalVarCombo->currentData().toString());
        }
        setInputBinding(config, editor.port.key, binding);
    }

    if (m_type == FlowNodeType::WritePlc || m_type == FlowNodeType::WriteVisionVar)
        config->remove(QStringLiteral("value"));
    if (m_type == FlowNodeType::Delay)
        config->remove(QStringLiteral("delayMs"));
    if (m_type == FlowNodeType::ConvertAngle || m_type == FlowNodeType::HomeAngle) {
        config->remove(QStringLiteral("angle"));
        config->remove(QStringLiteral("sourceNodeId"));
    }
}

bool FlowInputBindingsPanel::validateBindings(QString *errorMessage) const
{
    for (const BindingEditor &editor : m_editors) {
        const FlowInputBindMode mode = inputBindModeFromString(editor.modeCombo->currentData().toString());
        const GlobalVariableType globalType = globalTypeFromPortType(editor.port.valueType);

        if (mode == FlowInputBindMode::Fixed) {
            const QString value = readFixedValue(editor);
            QString typeError;
            if (!validateGlobalVariableValue(globalType, value, &typeError)) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("%1: %2").arg(editor.port.label, typeError);
                return false;
            }
            continue;
        }

        if (mode == FlowInputBindMode::Global) {
            const QString globalId = editor.globalVarCombo->currentData().toString();
            if (globalId.isEmpty()) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("请为 %1 选择全局变量").arg(editor.port.label);
                return false;
            }
            const GlobalVariableEntry entry = AppSettings::instance()->globalVariableById(globalId);
            if (entry.id.isEmpty()) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("全局变量不存在");
                return false;
            }
            continue;
        }

        const QString sourceId = editor.upstreamNodeCombo->currentData().toString();
        const QString outputKey = editor.upstreamOutputCombo->currentData().toString();
        if (sourceId.isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请为 %1 选择上游前节点").arg(editor.port.label);
            return false;
        }
        if (outputKey.isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请为 %1 选择上游输出键").arg(editor.port.label);
            return false;
        }

        if (m_node && m_scene) {
            bool isPredecessor = false;
            for (FlowNodeItem *pred : predecessorNodes()) {
                if (pred->nodeId() == sourceId) {
                    isPredecessor = true;
                    break;
                }
            }
            if (!isPredecessor) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("%1 的上游节点必须是当前模块的前节点")
                                          .arg(editor.port.label);
                return false;
            }
        }

        if (m_scene) {
            FlowNodeItem *sourceNode = m_scene->nodeById(sourceId);
            if (!sourceNode) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("上游节点不存在");
                return false;
            }
            const FlowPortValueType sourceType = outputPortValueType(sourceNode->nodeType(), outputKey);
            if (!flowPortValueTypesCompatible(editor.port.valueType, sourceType)) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("%1 与上游输出类型不匹配").arg(editor.port.label);
                return false;
            }
        }
    }
    return true;
}
