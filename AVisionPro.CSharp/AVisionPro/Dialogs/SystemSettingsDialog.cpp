#include "SystemSettingsDialog.h"
#include "Settings/AppSettings.h"

#include <QDialogButtonBox>
#include <QFormLayout>
#include <QGroupBox>
#include <QLabel>
#include <QMessageBox>
#include <QPushButton>
#include <QSpinBox>
#include <QVBoxLayout>

namespace {
QString buildLayoutPreview(int rows, int cols)
{
    if (!isValidLayoutGrid(rows, cols))
        return QStringLiteral("请输入有效的行数和列数");

    const int cellWidth = 8;
    QString preview;

    auto horizontalLine = [cellWidth, cols]() {
        QString line = QStringLiteral("┌");
        for (int c = 0; c < cols; ++c) {
            line += QString(cellWidth, QChar('-'));
            line += (c < cols - 1) ? QStringLiteral("┬") : QStringLiteral("┐");
        }
        return line;
    };

    auto middleLine = [cellWidth, cols]() {
        QString line = QStringLiteral("├");
        for (int c = 0; c < cols; ++c) {
            line += QString(cellWidth, QChar('-'));
            line += (c < cols - 1) ? QStringLiteral("┼") : QStringLiteral("┤");
        }
        return line;
    };

    auto bottomLine = [cellWidth, cols]() {
        QString line = QStringLiteral("└");
        for (int c = 0; c < cols; ++c) {
            line += QString(cellWidth, QChar('-'));
            line += (c < cols - 1) ? QStringLiteral("┴") : QStringLiteral("┘");
        }
        return line;
    };

    preview += horizontalLine() + QChar('\n');

    int cellIndex = 1;
    for (int r = 0; r < rows; ++r) {
        preview += QChar('|');
        for (int c = 0; c < cols; ++c) {
            const QString label = QStringLiteral("图像%1").arg(cellIndex++);
            preview += label.leftJustified(cellWidth - 1, QChar(' ')) + QChar('|');
        }
        preview += QChar('\n');
        if (r < rows - 1)
            preview += middleLine() + QChar('\n');
    }

    preview += bottomLine();
    return preview;
}
}

SystemSettingsDialog::SystemSettingsDialog(bool readOnly, QWidget *parent)
    : QDialog(parent)
    , m_readOnly(readOnly)
{
    setWindowTitle(QStringLiteral("系统设置"));
    setModal(true);
    resize(460, 340);

    m_spinRows = new QSpinBox(this);
    m_spinRows->setRange(1, 4);
    m_spinCols = new QSpinBox(this);
    m_spinCols->setRange(1, 4);

    m_lblPreview = new QLabel(this);
    m_lblPreview->setMinimumHeight(140);
    m_lblPreview->setAlignment(Qt::AlignCenter);
    m_lblPreview->setObjectName(QStringLiteral("lblLayoutPreview"));

    auto *layoutGroup = new QGroupBox(QStringLiteral("图像窗口排列"), this);
    auto *layoutForm = new QFormLayout(layoutGroup);
    layoutForm->addRow(QStringLiteral("行数:"), m_spinRows);
    layoutForm->addRow(QStringLiteral("列数:"), m_spinCols);
    layoutForm->addRow(QStringLiteral("预览:"), m_lblPreview);

    auto *hintLabel = new QLabel(
        QStringLiteral("仅图像显示区域按行列分割，连接栏和通讯日志位置不变"), this);
    hintLabel->setStyleSheet(QStringLiteral("color: #8a9aaa;"));
    layoutForm->addRow(QString(), hintLabel);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Save | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_readOnly) {
            reject();
            return;
        }
        if (!isValidLayoutGrid(layoutRows(), layoutCols())) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("行数和列数至少为 1"));
            return;
        }
        saveSettings();
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    if (m_readOnly) {
        buttonBox->button(QDialogButtonBox::Save)->setText(QStringLiteral("关闭"));
        m_spinRows->setReadOnly(true);
        m_spinCols->setReadOnly(true);
    }

    connect(m_spinRows, QOverload<int>::of(&QSpinBox::valueChanged), this, &SystemSettingsDialog::onGridChanged);
    connect(m_spinCols, QOverload<int>::of(&QSpinBox::valueChanged), this, &SystemSettingsDialog::onGridChanged);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addWidget(layoutGroup);
    mainLayout->addWidget(buttonBox);

    loadSettings();
    updatePreview();
}

int SystemSettingsDialog::layoutRows() const
{
    return m_spinRows->value();
}

int SystemSettingsDialog::layoutCols() const
{
    return m_spinCols->value();
}

void SystemSettingsDialog::onGridChanged()
{
    updatePreview();
    if (isValidLayoutGrid(layoutRows(), layoutCols()))
        emit layoutPreviewRequested(layoutRows(), layoutCols());
}

void SystemSettingsDialog::loadSettings()
{
    const AppSettings *settings = AppSettings::instance();
    m_spinRows->setValue(settings->layoutRows());
    m_spinCols->setValue(settings->layoutCols());
}

void SystemSettingsDialog::saveSettings()
{
    AppSettings *settings = AppSettings::instance();
    settings->setLayoutGrid(layoutRows(), layoutCols());
    settings->save();
}

void SystemSettingsDialog::updatePreview()
{
    m_lblPreview->setText(buildLayoutPreview(layoutRows(), layoutCols()));
}
