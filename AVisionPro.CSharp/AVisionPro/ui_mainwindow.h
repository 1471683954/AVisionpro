/********************************************************************************
** Form generated from reading UI file 'mainwindow.ui'
**
** Created by: Qt User Interface Compiler version 5.12.12
**
** WARNING! All changes made in this file will be lost when recompiling UI file!
********************************************************************************/

#ifndef UI_MAINWINDOW_H
#define UI_MAINWINDOW_H

#include <QtCore/QVariant>
#include <QtWidgets/QApplication>
#include <QtWidgets/QGroupBox>
#include <QtWidgets/QHBoxLayout>
#include <QtWidgets/QMainWindow>
#include <QtWidgets/QPushButton>
#include <QtWidgets/QSpacerItem>
#include <QtWidgets/QTextEdit>
#include <QtWidgets/QVBoxLayout>
#include <QtWidgets/QWidget>

QT_BEGIN_NAMESPACE

class Ui_MainWindow
{
public:
    QWidget *centralwidget;
    QVBoxLayout *verticalLayout_main;
    QGroupBox *groupImage;
    QVBoxLayout *verticalLayout_image;
    QGroupBox *groupLog;
    QVBoxLayout *verticalLayout_log;
    QTextEdit *textLog;
    QHBoxLayout *horizontalLayout_log;
    QPushButton *btnClearLog;
    QSpacerItem *horizontalSpacer_log;

    void setupUi(QMainWindow *MainWindow)
    {
        if (MainWindow->objectName().isEmpty())
            MainWindow->setObjectName(QString::fromUtf8("MainWindow"));
        MainWindow->resize(960, 720);
        centralwidget = new QWidget(MainWindow);
        centralwidget->setObjectName(QString::fromUtf8("centralwidget"));
        verticalLayout_main = new QVBoxLayout(centralwidget);
        verticalLayout_main->setSpacing(8);
        verticalLayout_main->setObjectName(QString::fromUtf8("verticalLayout_main"));
        verticalLayout_main->setContentsMargins(10, 10, 10, 10);
        groupImage = new QGroupBox(centralwidget);
        groupImage->setObjectName(QString::fromUtf8("groupImage"));
        QSizePolicy sizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);
        sizePolicy.setHorizontalStretch(1);
        sizePolicy.setVerticalStretch(1);
        sizePolicy.setHeightForWidth(groupImage->sizePolicy().hasHeightForWidth());
        groupImage->setSizePolicy(sizePolicy);
        verticalLayout_image = new QVBoxLayout(groupImage);
        verticalLayout_image->setSpacing(0);
        verticalLayout_image->setObjectName(QString::fromUtf8("verticalLayout_image"));
        verticalLayout_image->setContentsMargins(4, 4, 4, 4);

        verticalLayout_main->addWidget(groupImage);

        groupLog = new QGroupBox(centralwidget);
        groupLog->setObjectName(QString::fromUtf8("groupLog"));
        QSizePolicy sizePolicy1(QSizePolicy::Expanding, QSizePolicy::Fixed);
        sizePolicy1.setHorizontalStretch(0);
        sizePolicy1.setVerticalStretch(0);
        sizePolicy1.setHeightForWidth(groupLog->sizePolicy().hasHeightForWidth());
        groupLog->setSizePolicy(sizePolicy1);
        verticalLayout_log = new QVBoxLayout(groupLog);
        verticalLayout_log->setObjectName(QString::fromUtf8("verticalLayout_log"));
        textLog = new QTextEdit(groupLog);
        textLog->setObjectName(QString::fromUtf8("textLog"));
        sizePolicy1.setHeightForWidth(textLog->sizePolicy().hasHeightForWidth());
        textLog->setSizePolicy(sizePolicy1);
        textLog->setMinimumSize(QSize(0, 120));
        textLog->setMaximumSize(QSize(16777215, 160));
        textLog->setReadOnly(true);

        verticalLayout_log->addWidget(textLog);

        horizontalLayout_log = new QHBoxLayout();
        horizontalLayout_log->setObjectName(QString::fromUtf8("horizontalLayout_log"));
        btnClearLog = new QPushButton(groupLog);
        btnClearLog->setObjectName(QString::fromUtf8("btnClearLog"));

        horizontalLayout_log->addWidget(btnClearLog);

        horizontalSpacer_log = new QSpacerItem(40, 20, QSizePolicy::Expanding, QSizePolicy::Minimum);

        horizontalLayout_log->addItem(horizontalSpacer_log);


        verticalLayout_log->addLayout(horizontalLayout_log);


        verticalLayout_main->addWidget(groupLog);

        MainWindow->setCentralWidget(centralwidget);

        retranslateUi(MainWindow);

        QMetaObject::connectSlotsByName(MainWindow);
    } // setupUi

    void retranslateUi(QMainWindow *MainWindow)
    {
        MainWindow->setWindowTitle(QApplication::translate("MainWindow", "AVisionPro - \350\247\206\350\247\211\347\233\221\346\216\247\345\256\242\346\210\267\347\253\257", nullptr));
        groupImage->setTitle(QApplication::translate("MainWindow", "\345\233\276\345\203\217\346\230\276\347\244\272", nullptr));
        groupLog->setTitle(QApplication::translate("MainWindow", "\351\200\232\350\256\257\346\227\245\345\277\227", nullptr));
        btnClearLog->setText(QApplication::translate("MainWindow", "\346\270\205\347\251\272\346\227\245\345\277\227", nullptr));
    } // retranslateUi

};

namespace Ui {
    class MainWindow: public Ui_MainWindow {};
} // namespace Ui

QT_END_NAMESPACE

#endif // UI_MAINWINDOW_H
