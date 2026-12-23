#include "NetGuardFilesConfigurationPage.h"

#include <QCheckBox>
#include <QFormLayout>
#include <QGroupBox>
#include <QLabel>
#include <QLineEdit>
#include <QMessageBox>
#include <QSignalBlocker>
#include <QSpinBox>
#include <QVBoxLayout>

#include "NetGuardFilesSettings.h"

NetGuardFilesConfigurationPage::NetGuardFilesConfigurationPage( QWidget* parent ) :
	ConfigurationPage( parent )
{
	setWindowTitle( tr( "NetGuard Files — передача файлов" ) );

	auto* layout = new QVBoxLayout( this );
	layout->setContentsMargins( 24, 24, 24, 24 );

	auto* title = new QLabel( tr( "<h2>Передача файлов</h2>" ), this );
	layout->addWidget( title );

	auto* description = new QLabel(
		tr( "Настройки кнопки «Передать файлы» в Veyon Master. "
			"Служба Veyon на ученических ПК принимает файлы на TCP-порт 47010; "
			"этот порт задаётся установщиком и здесь не меняется." ), this );
	description->setWordWrap( true );
	layout->addWidget( description );

	auto* group = new QGroupBox( tr( "Параметры" ), this );
	auto* form = new QFormLayout( group );

	m_buttonEnabled = new QCheckBox( tr( "Показывать кнопку «Передать файлы» в Veyon Master" ), group );
	m_buttonEnabled->setObjectName( QStringLiteral( "filesButtonEnabled" ) );
	form->addRow( m_buttonEnabled );

	m_destination = new QLineEdit( group );
	m_destination->setObjectName( QStringLiteral( "filesDestination" ) );
	m_destination->setPlaceholderText( QStringLiteral( "C:\\Exchange" ) );
	form->addRow( tr( "Папка по умолчанию:" ), m_destination );

	m_maxParallel = new QSpinBox( group );
	m_maxParallel->setObjectName( QStringLiteral( "filesMaxParallel" ) );
	m_maxParallel->setRange( 1, 16 );
	m_maxParallel->setSuffix( tr( " ПК" ) );
	form->addRow( tr( "Одновременно передавать на:" ), m_maxParallel );

	layout->addWidget( group );

	auto* hint = new QLabel(
		tr( "Изменение видимости кнопки применяется после перезапуска Veyon Master. "
			"Папка и число потоков читаются при открытии диалога передачи." ), this );
	hint->setWordWrap( true );
	hint->setStyleSheet( QStringLiteral( "color: #666;" ) );
	layout->addWidget( hint );

	m_status = new QLabel( this );
	m_status->setObjectName( QStringLiteral( "filesStatus" ) );
	m_status->setWordWrap( true );
	layout->addWidget( m_status );

	layout->addStretch();

	connect( m_buttonEnabled, &QCheckBox::toggled, this, [this]() { emit widgetsChanged(); } );
	connect( m_destination, &QLineEdit::textChanged, this, [this]() { emit widgetsChanged(); } );
	connect( m_maxParallel, QOverload<int>::of( &QSpinBox::valueChanged ), this, [this]() { emit widgetsChanged(); } );

	updateStatus();
}

void NetGuardFilesConfigurationPage::resetWidgets()
{
	const QSignalBlocker blockButton( m_buttonEnabled );
	const QSignalBlocker blockDestination( m_destination );
	const QSignalBlocker blockParallel( m_maxParallel );

	m_buttonEnabled->setChecked( NetGuardFilesSettings::buttonEnabled() );
	m_destination->setText( NetGuardFilesSettings::defaultDestination() );
	m_maxParallel->setValue( NetGuardFilesSettings::maxParallel() );
	updateStatus();
}

void NetGuardFilesConfigurationPage::connectWidgetsToProperties()
{
	// Signals are connected in the constructor.
}

void NetGuardFilesConfigurationPage::applyConfiguration()
{
	const QString destination = m_destination->text().trimmed();
	if( destination.isEmpty() )
	{
		QMessageBox::warning( this, tr( "NetGuard Files" ), tr( "Укажите папку назначения по умолчанию." ) );
		return;
	}

	if( NetGuardFilesSettings::setButtonEnabled( m_buttonEnabled->isChecked() ) == false ||
		NetGuardFilesSettings::setDefaultDestination( destination ) == false ||
		NetGuardFilesSettings::setMaxParallel( m_maxParallel->value() ) == false )
	{
		QMessageBox::critical( this, tr( "NetGuard Files" ),
							   tr( "Не удалось сохранить настройки в реестре. Запустите конфигуратор от администратора." ) );
		return;
	}

	updateStatus();
}

void NetGuardFilesConfigurationPage::updateStatus()
{
	if( m_buttonEnabled->isChecked() )
	{
		m_status->setText( tr( "Кнопка передачи включена." ) );
		m_status->setStyleSheet( QStringLiteral( "color: #1b7f3a;" ) );
	}
	else
	{
		m_status->setText( tr( "Кнопка передачи выключена." ) );
		m_status->setStyleSheet( QStringLiteral( "color: #777;" ) );
	}
}
