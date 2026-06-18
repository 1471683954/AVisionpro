#ifndef FLOWINPUTBINDINGSPANEL_H
#define FLOWINPUTBINDINGSPANEL_H

#include <QWidget>
#include <QJsonObject>
#include <QHash>
#include "FlowNodeInputBinding.h"
#include "FlowNodeTypes.h"

class FlowNodeItem;
class FlowScene;
class QComboBox;
class QFormLayout;
class QLineEdit;
class QStackedWidget;

class FlowInputBindingsPanel : public QWidget
{
    Q_OBJECT

public:
    explicit FlowInputBindingsPanel(FlowNodeType type, FlowScene *scene, FlowNodeItem *node,
                                    QWidget *parent = nullptr);

    void loadFromConfig(const QJsonObject &config);
    void saveToConfig(QJsonObject *config) const;
    bool validateBindings(QString *errorMessage) const;

private slots:
    void onModeChanged();
    void onUpstreamNodeChanged();
    void refreshUpstreamOutputKeys(QComboBox *outputCombo, const QString &sourceNodeId,
                                   FlowPortValueType expectedType);

private:
    struct BindingEditor {
        FlowInputPortDef port;
        QComboBox *modeCombo = nullptr;
        QStackedWidget *stack = nullptr;
        QLineEdit *fixedEdit = nullptr;
        QComboBox *upstreamNodeCombo = nullptr;
        QComboBox *upstreamOutputCombo = nullptr;
        QComboBox *globalVarCombo = nullptr;
    };

    void buildEditors();
    QVector<FlowNodeItem *> predecessorNodes() const;
    void populateGlobalVarCombo(QComboBox *combo, FlowPortValueType type, const QString &selectedId);
    void populateUpstreamNodeCombo(QComboBox *combo, const QString &selectedId);
    BindingEditor *editorForPort(const QString &key);
    QString legacyFixedValue(const QJsonObject &config, const QString &key) const;
    QString readFixedValue(const BindingEditor &editor) const;

    FlowNodeType m_type;
    FlowScene *m_scene;
    FlowNodeItem *m_node;
    QFormLayout *m_layout;
    QVector<BindingEditor> m_editors;
};

#endif // FLOWINPUTBINDINGSPANEL_H
