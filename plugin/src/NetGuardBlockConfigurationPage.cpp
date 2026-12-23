#include "NetGuardBlockConfigurationPage.h"

#include <QCheckBox>
#include <QLabel>
#include <QMessageBox>
#include <QSignalBlocker>
#include <QVBoxLayout>

#include "NetGuardBlockSettings.h"

NetGuardBlockConfigurationPage::NetGuardBlockConfigurationPage( QWidget* parent ) :
	ConfigurationPage( parent )
{
	setWindowTitle( tr( "NetGuard — блокировка интернета" ) );

	auto* layout = new QVBoxLayout( this );
	layout->setContentsMargins( 24, 24, 24, 24 );

	auto* title = new QLabel( tr( "<h2>Блокировка интернета</h2>" ), this );
	layout->addWidget( title );

	auto* description = new QLabel(
		tr( "Настройки определяют, какие кнопки плагина показывать в Veyon Master. "
			"Сами правила блокировки по-прежнему применяются к выбранным компьютерам." ), this );
	description->setWordWrap( true );
	layout->addWidget( description );

	m_buttonsEnabled = new QCheckBox( tr( "Показывать кнопки «Выключить интернет» и «Включить интернет»" ), this );
	m_buttonsEnabled->setObjectName( QStringLiteral( "blockButtonsEnabled" ) );
	layout->addWidget( m_buttonsEnabled );

	m_statusEnabled = new QCheckBox( tr( "Показывать индикатор «Интернет отключён» на плитках компьютеров" ), this );
	m_statusEnabled->setObjectName( QStringLiteral( "blockStatusEnabled" ) );
	layout->addWidget( m_statusEnabled );

	auto* hint = new QLabel(
		tr( "Изменения вступают в силу после перезапуска Veyon Master: "
			"список кнопок формируется при загрузке плагина." ), this );
	hint->setWordWrap( true );
	hint->setStyleSheet( QStringLiteral( "color: #666;" ) );
	layout->addWidget( hint );

	m_status = new QLabel( this );
	m_status->setObjectName( QStringLiteral( "blockStatus" ) );
	m_status->setWordWrap( true );
	layout->addWidget( m_status );

	layout->addStretch();

	connect( m_buttonsEnabled, &QCheckBox::toggled, this, [this]() { emit widgetsChanged(); } );
	connect( m_statusEnabled, &QCheckBox::toggled, this, [this]() { emit widgetsChanged(); } );

	updateStatus();
}

void NetGuardBlockConfigurationPage::resetWidgets()
{
	const QSignalBlocker blockButtons( m_buttonsEnabled );
	const QSignalBlocker blockStatus( m_statusEnabled );

	m_buttonsEnabled->setChecked( NetGuardBlockSettings::buttonsEnabled() );
	m_statusEnabled->setChecked( NetGuardBlockSettings::statusEnabled() );
	updateStatus();
}

void NetGuardBlockConfigurationPage::connectWidgetsToProperties()
{
	// Signals are connected in the constructor.
}

void NetGuardBlockConfigurationPage::applyConfiguration()
{
	if( NetGuardBlockSettings::setButtonsEnabled( m_buttonsEnabled->isChecked() ) == false ||
		NetGuardBlockSettings::setStatusEnabled( m_statusEnabled->isChecked() ) == false )
	{
		QMessageBox::critical( this, tr( "NetGuard" ),
							   tr( "Не удалось сохранить настройки в реестре. Запустите конфигуратор от администратора." ) );
		return;
	}

	updateStatus();
}

void NetGuardBlockConfigurationPage::updateStatus()
{
	if( m_buttonsEnabled->isChecked() && m_statusEnabled->isChecked() )
	{
		m_status->setText( tr( "Кнопки и индикатор включены." ) );
		m_status->setStyleSheet( QStringLiteral( "color: #1b7f3a;" ) );
	}
	else if( m_buttonsEnabled->isChecked() )
	{
		m_status->setText( tr( "Кнопки включены, индикатор выключен." ) );
		m_status->setStyleSheet( QStringLiteral( "color: #1b7f3a;" ) );
	}
	else if( m_statusEnabled->isChecked() )
	{
		m_status->setText( tr( "Кнопки выключены, индикатор включён." ) );
		m_status->setStyleSheet( QStringLiteral( "color: #b36b00;" ) );
	}
	else
	{
		m_status->setText( tr( "Кнопки и индикатор выключены." ) );
		m_status->setStyleSheet( QStringLiteral( "color: #777;" ) );
	}
}
