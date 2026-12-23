#include "MasterLockConfigurationPage.h"

#include "PasswordField.h"

#include <QCheckBox>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QLabel>
#include <QLineEdit>
#include <QMessageBox>
#include <QSignalBlocker>
#include <QSpinBox>
#include <QVBoxLayout>

#include "MasterLockSettings.h"

MasterLockConfigurationPage::MasterLockConfigurationPage( QWidget* parent ) :
	ConfigurationPage( parent )
{
	setWindowTitle( tr( "Пароль Veyon Master" ) );

	auto* layout = new QVBoxLayout( this );
	layout->setContentsMargins( 24, 24, 24, 24 );

	auto* title = new QLabel( tr( "<h2>Пароль на запуск Veyon Master</h2>" ), this );
	layout->addWidget( title );

	auto* description = new QLabel(
		tr( "Плагин запрашивает пароль при запуске Veyon Master. "
			"Настройка выполняется в конфигураторе, который запускается от администратора, "
			"поэтому изменить или отключить защиту может только администратор." ), this );
	description->setWordWrap( true );
	layout->addWidget( description );

	auto* group = new QGroupBox( tr( "Защита паролем" ), this );
	auto* groupLayout = new QVBoxLayout( group );

	m_enabled = new QCheckBox( tr( "Требовать пароль при запуске Veyon Master" ), group );
	m_enabled->setObjectName( QStringLiteral( "requirePassword" ) );
	groupLayout->addWidget( m_enabled );

	auto* form = new QFormLayout;
	m_password = new PasswordField( group );
	m_password->setObjectName( QStringLiteral( "newPassword" ) );
	m_password->setPlaceholderText( tr( "Оставьте пустым, чтобы не менять" ) );
	m_confirm = new PasswordField( group );
	m_confirm->setObjectName( QStringLiteral( "confirmPassword" ) );
	m_confirm->setPlaceholderText( tr( "Повторите новый пароль" ) );
	form->addRow( tr( "Новый пароль:" ), m_password );
	form->addRow( tr( "Повтор:" ), m_confirm );
	groupLayout->addLayout( form );

	auto* attemptsLayout = new QHBoxLayout;
	m_limitAttempts = new QCheckBox( tr( "Ограничивать число попыток входа" ), group );
	m_limitAttempts->setObjectName( QStringLiteral( "limitAttempts" ) );
	m_maxAttempts = new QSpinBox( group );
	m_maxAttempts->setObjectName( QStringLiteral( "maxAttempts" ) );
	m_maxAttempts->setRange( 1, 20 );
	m_maxAttempts->setValue( 3 );
	m_maxAttempts->setSuffix( tr( " попыток" ) );
	m_maxAttempts->setEnabled( false );
	attemptsLayout->addWidget( m_limitAttempts );
	attemptsLayout->addWidget( m_maxAttempts );
	attemptsLayout->addStretch();
	groupLayout->addLayout( attemptsLayout );

	auto* hint = new QLabel(
		tr( "Чтобы сменить пароль, заполните оба поля и нажмите «Применить». "
			"Чтобы отключить защиту, снимите галочку и нажмите «Применить». "
			"По умолчанию число попыток входа не ограничено." ), group );
	hint->setWordWrap( true );
	hint->setStyleSheet( QStringLiteral( "color: #666;" ) );
	groupLayout->addWidget( hint );

	m_status = new QLabel( group );
	m_status->setObjectName( QStringLiteral( "status" ) );
	m_status->setWordWrap( true );
	groupLayout->addWidget( m_status );

	layout->addWidget( group );
	layout->addStretch();

	connect( m_enabled, &QCheckBox::toggled, this, [this]() { emit widgetsChanged(); } );
	connect( m_password->lineEdit(), &QLineEdit::textChanged, this, [this]() { emit widgetsChanged(); } );
	connect( m_confirm->lineEdit(), &QLineEdit::textChanged, this, [this]() { emit widgetsChanged(); } );
	connect( m_limitAttempts, &QCheckBox::toggled, this, [this]( bool checked ) {
		m_maxAttempts->setEnabled( checked );
		emit widgetsChanged();
	} );
	connect( m_maxAttempts, QOverload<int>::of( &QSpinBox::valueChanged ), this, [this]( int ) { emit widgetsChanged(); } );

	updateStatus();
}

void MasterLockConfigurationPage::resetWidgets()
{
	const QSignalBlocker blockEnabled( m_enabled );
	const QSignalBlocker blockPassword( m_password->lineEdit() );
	const QSignalBlocker blockConfirm( m_confirm->lineEdit() );
	const QSignalBlocker blockLimit( m_limitAttempts );
	const QSignalBlocker blockMax( m_maxAttempts );

	m_enabled->setChecked( MasterLockSettings::isEnabled() );
	const int maxAttempts = MasterLockSettings::maxAttempts();
	m_limitAttempts->setChecked( maxAttempts > 0 );
	m_maxAttempts->setValue( maxAttempts > 0 ? maxAttempts : 3 );
	m_maxAttempts->setEnabled( maxAttempts > 0 );
	m_password->clear();
	m_confirm->clear();
	updateStatus();
}

void MasterLockConfigurationPage::connectWidgetsToProperties()
{
	// Signals are connected in the constructor. The configurator calls this
	// method once to let pages connect UI state to their configuration.
}

void MasterLockConfigurationPage::applyConfiguration()
{
	const int maxAttempts = m_limitAttempts->isChecked() ? m_maxAttempts->value() : 0;
	if( MasterLockSettings::setMaxAttempts( maxAttempts ) == false )
	{
		QMessageBox::critical( this, tr( "Пароль Veyon Master" ),
							   tr( "Не удалось сохранить ограничение попыток в реестре. Запустите конфигуратор от администратора." ) );
		return;
	}

	if( m_enabled->isChecked() == false )
	{
		if( MasterLockSettings::setEnabled( false ) == false )
		{
			QMessageBox::critical( this, tr( "Пароль Veyon Master" ),
								   tr( "Не удалось отключить защиту в реестре. Запустите конфигуратор от администратора." ) );
			return;
		}

		const QSignalBlocker blockPassword( m_password->lineEdit() );
		const QSignalBlocker blockConfirm( m_confirm->lineEdit() );
		m_password->clear();
		m_confirm->clear();

		updateStatus();
		return;
	}

	const QString password = m_password->text();
	const QString confirmation = m_confirm->text();

	if( password.isEmpty() && confirmation.isEmpty() )
	{
		MasterLockSettings::setEnabled( true );
		updateStatus();
		return;
	}

	if( password.length() < 4 )
	{
		QMessageBox::warning( this, tr( "Пароль Veyon Master" ),
							  tr( "Пароль должен быть не короче 4 символов." ) );
		return;
	}

	if( password != confirmation )
	{
		QMessageBox::warning( this, tr( "Пароль Veyon Master" ), tr( "Пароли не совпадают." ) );
		return;
	}

	QString error;
	if( MasterLockSettings::setPassword( password, &error ) == false )
	{
		QMessageBox::critical( this, tr( "Пароль Veyon Master" ), error );
		return;
	}

	const QSignalBlocker blockPassword( m_password->lineEdit() );
	const QSignalBlocker blockConfirm( m_confirm->lineEdit() );
	m_password->clear();
	m_confirm->clear();

	updateStatus();
}

void MasterLockConfigurationPage::updateStatus()
{
	const int maxAttempts = MasterLockSettings::maxAttempts();
	const QString attemptsText = maxAttempts > 0
		? tr( " Лимит попыток: %1." ).arg( maxAttempts )
		: tr( " Число попыток не ограничено." );

	if( m_enabled->isChecked() == false )
	{
		m_status->setText( tr( "Защита выключена: Veyon Master запускается без пароля." ) + attemptsText );
		m_status->setStyleSheet( QStringLiteral( "color: #777;" ) );
		return;
	}

	if( MasterLockSettings::hasPassword() )
	{
		m_status->setText( tr( "Защита включена: пароль задан." ) + attemptsText );
		m_status->setStyleSheet( QStringLiteral( "color: #1b7f3a;" ) );
	}
	else
	{
		m_status->setText( tr( "Защита включена, но пароль ещё не задан. Задайте пароль и нажмите «Применить»." ) + attemptsText );
		m_status->setStyleSheet( QStringLiteral( "color: #b36b00;" ) );
	}
}
