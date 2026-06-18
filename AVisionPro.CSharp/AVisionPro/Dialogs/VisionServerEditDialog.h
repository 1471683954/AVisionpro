#ifndef VISIONSERVEREDITDIALOG_H
#define VISIONSERVEREDITDIALOG_H

#include <QDialog>
#include "Settings/VisionServerEntry.h"

class QCheckBox;
class QLineEdit;
class QSpinBox;

class VisionServerEditDialog : public QDialog
{
    Q_OBJECT

public:
    explicit VisionServerEditDialog(const VisionServerEntry &entry, QWidget *parent = nullptr);

    VisionServerEntry entry() const;

private:
    QLineEdit *m_editName;
    QLineEdit *m_editHost;
    QSpinBox *m_spinPort;
    QCheckBox *m_chkAutoReconnect;
    VisionServerEntry m_entry;
};

#endif // VISIONSERVEREDITDIALOG_H
