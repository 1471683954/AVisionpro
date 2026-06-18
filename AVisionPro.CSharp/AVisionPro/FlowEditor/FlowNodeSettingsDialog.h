#ifndef FLOWNODESETTINGSDIALOG_H
#define FLOWNODESETTINGSDIALOG_H

#include <QDialog>
#include <QJsonObject>
#include <QSet>
#include "FlowNodeTypes.h"

class FlowInputBindingsPanel;

class FlowNodeItem;
class FlowScene;
class QCheckBox;
class QComboBox;
class QDoubleSpinBox;
class QLabel;
class QLineEdit;
class QPushButton;
class QSpinBox;
class QStackedWidget;
class QTableWidget;
class QWidget;

class FlowNodeSettingsDialog : public QDialog
{
    Q_OBJECT

public:
    FlowNodeSettingsDialog(FlowNodeType type, const QString &title,
                           const QJsonObject &config, QWidget *parent = nullptr,
                           FlowScene *scene = nullptr, FlowNodeItem *node = nullptr);

    QString title() const;
    QJsonObject config() const;
    void setRunEnabled(bool enabled);
    void applyBranchTargetSelections();

signals:
    void runRequested();

private slots:
    void onFetchVisionVariables();
    void onRunClicked();
    void onBrowseSaveFolder();

private:
    bool validateInputs(QString *errorMessage) const;
    void populateDisplayWindows();
    void applyMergedConfig(const QJsonObject &merged);
    QWidget *buildPage(FlowNodeType type);
    QComboBox *createOperatorCombo(QWidget *parent) const;
    QComboBox *createPlcReadSourceCombo(QWidget *parent, const QString &selectedId) const;
    QComboBox *createBranchSourceCombo(QWidget *parent, const QString &selectedId) const;
    QComboBox *createOutputSourceCombo(QWidget *parent, const QString &selectedId) const;
    QComboBox *createMatSourceCombo(QWidget *parent, const QString &selectedId) const;
    QComboBox *createBoolSourceCombo(QWidget *parent, const QString &selectedId) const;
    QSet<QString> upstreamVisionVarSourceNodeIds() const;
    QSet<QString> upstreamMatSourceNodeIds() const;
    void refreshMatSourceHint();
    QComboBox *createPlcVariableCombo(QWidget *parent, const QString &selectedId) const;
    void configureBranchTable();
    void populateBranchTable(const QJsonArray &branches, const QString &legacySourceNodeId = QString());
    QJsonArray branchTableToJson() const;
    void addBranchRow(const QJsonObject &entry = QJsonObject());
    void refreshBranchRowIndices();
    void refreshBranchTargets();
    void refreshMotorCurrentAngleLabel();
    void configurePathSegmentTable();
    void populatePathSegmentTable(const QJsonArray &segments);
    QJsonArray pathSegmentTableToJson() const;
    void addPathSegmentRow(const QJsonObject &segment = QJsonObject());
    void refreshPathSegmentRowIndices();
    void updatePathSegmentValueCell(int row, const QString &type, const QJsonObject &segment = QJsonObject());

    FlowNodeType m_type;
    FlowScene *m_flowScene;
    FlowNodeItem *m_flowNode;
    QLineEdit *m_editTitle;
    QCheckBox *m_chkModuleEnabled;
    QPushButton *m_btnRun;
    QStackedWidget *m_stack;
    QComboBox *m_comboPlcVarRead;
    QComboBox *m_comboPlcVarWrite;
    QLineEdit *m_editWriteValue;
    QLineEdit *m_editVarName;
    QComboBox *m_comboVisionProcessServer;
    QComboBox *m_comboAlgorithm;
    QSpinBox *m_spinDelay;
    QTableWidget *m_branchTable;
    QPushButton *m_btnAddBranch;
    QPushButton *m_btnRemoveBranch;
    QComboBox *m_comboVisionServer;
    QPushButton *m_btnFetchMatVars;
    QLabel *m_lblFetchStatus;
    QComboBox *m_comboMatVar;
    QComboBox *m_comboMatSourceNode;
    QComboBox *m_comboBoolSourceNode;
    QLabel *m_lblMatSourceHint;
    QComboBox *m_comboVisionVar;
    QComboBox *m_comboVisionVarType;
    QComboBox *m_comboDisplayWindow;
    QDoubleSpinBox *m_spinAngleInput;
    QComboBox *m_comboAngleSourceNode;
    QComboBox *m_comboSerialPort;
    QDoubleSpinBox *m_spinMotorSpeed;
    QLabel *m_lblMotorCurrentAngle;
    QLineEdit *m_editSaveFolder;
    QPushButton *m_btnBrowseSaveFolder;
    QTableWidget *m_pathSegmentTable;
    QPushButton *m_btnAddPathSegment;
    QPushButton *m_btnRemovePathSegment;
    FlowInputBindingsPanel *m_inputBindingsPanel;
    bool m_refreshingBranchTargets;
};

#endif // FLOWNODESETTINGSDIALOG_H
