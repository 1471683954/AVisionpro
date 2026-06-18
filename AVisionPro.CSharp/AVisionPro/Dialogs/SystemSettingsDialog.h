#ifndef SYSTEMSETTINGSDIALOG_H
#define SYSTEMSETTINGSDIALOG_H

#include <QDialog>

class QLabel;
class QSpinBox;

class SystemSettingsDialog : public QDialog
{
    Q_OBJECT

public:
    explicit SystemSettingsDialog(bool readOnly, QWidget *parent = nullptr);

    int layoutRows() const;
    int layoutCols() const;

signals:
    void layoutPreviewRequested(int rows, int cols);

private slots:
    void onGridChanged();

private:
    void loadSettings();
    void saveSettings();
    void updatePreview();

    bool m_readOnly;
    QSpinBox *m_spinRows;
    QSpinBox *m_spinCols;
    QLabel *m_lblPreview;
};

#endif // SYSTEMSETTINGSDIALOG_H
