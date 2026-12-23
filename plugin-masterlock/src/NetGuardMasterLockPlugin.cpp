/*
 * NetGuard Master Lock - password protection for Veyon Master
 * Copyright (C) 2026 NetGuard
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 */

#include "NetGuardMasterLockPlugin.h"

#include <QCoreApplication>
#include <QDialog>
#include <QDialogButtonBox>
#include <QFileInfo>
#include <QFormLayout>
#include <QLabel>
#include <QLineEdit>
#include <QMessageBox>
#include <QSettings>
#include <QVBoxLayout>
#include <QWidget>
#include <cstdlib>

#include "MasterLockConfigurationPage.h"
#include "PasswordField.h"
#include "MasterLockSettings.h"

NetGuardMasterLockPlugin::NetGuardMasterLockPlugin( QObject* parent ) :
	QObject( parent )
{
	const QString executable = QFileInfo( QCoreApplication::applicationFilePath() ).baseName();
	if( executable.compare( QStringLiteral( "veyon-master" ), Qt::CaseInsensitive ) != 0 )
	{
		return;
	}

	gate();
}



Plugin::Uid NetGuardMasterLockPlugin::uid() const
{
	return Plugin::Uid( QStringLiteral( "{00000000-0000-0000-0000-000000000003}" ) );
}



QVersionNumber NetGuardMasterLockPlugin::version() const
{
	return QVersionNumber( 1, 1 );
}



QString NetGuardMasterLockPlugin::name() const
{
	return QStringLiteral( "NetGuardMasterLock" );
}



QString NetGuardMasterLockPlugin::description() const
{
	return tr( "Пароль на запуск Veyon Master" );
}



QString NetGuardMasterLockPlugin::vendor() const
{
	return QStringLiteral( "NetGuard" );
}



QString NetGuardMasterLockPlugin::copyright() const
{
	return QStringLiteral( "NetGuard" );
}



const FeatureList& NetGuardMasterLockPlugin::featureList() const
{
	return m_features;
}



bool NetGuardMasterLockPlugin::controlFeature( Feature::Uid featureUid,
											   Operation operation,
											   const QVariantMap& arguments,
											   const ComputerControlInterfaceList& computerControlInterfaces )
{
	Q_UNUSED( featureUid )
	Q_UNUSED( operation )
	Q_UNUSED( arguments )
	Q_UNUSED( computerControlInterfaces )

	return false;
}



ConfigurationPage* NetGuardMasterLockPlugin::createConfigurationPage()
{
	return new MasterLockConfigurationPage;
}



void NetGuardMasterLockPlugin::gate()
{
	if( MasterLockSettings::isEnabled() == false )
	{
		return;
	}

	QSettings settings( MasterLockSettings::settingsPath(), QSettings::NativeFormat );
	const QString stored = settings.value( QStringLiteral( "MasterPassword" ) ).toString();

	if( stored.isEmpty() )
	{
		if( setupPassword( settings ) == false )
		{
			deny();
		}
		return;
	}

	if( askPassword() == false )
	{
		deny();
	}
}



bool NetGuardMasterLockPlugin::setupPassword( QSettings& settings )
{
	QDialog dialog;
	dialog.setWindowTitle( tr( "Veyon Master — защита паролем" ) );
	dialog.setWindowFlag( Qt::WindowStaysOnTopHint, true );
	dialog.resize( 560, 250 );

	auto* layout = new QVBoxLayout( &dialog );
	auto* info = new QLabel( tr( "Задайте пароль, который будет запрашиваться при открытии Veyon Master." ), &dialog );
	info->setWordWrap( true );
	layout->addWidget( info );

	auto* form = new QFormLayout;
	auto* password = new PasswordField( &dialog );
	password->setPlaceholderText( tr( "Пароль" ) );
	auto* confirm = new PasswordField( &dialog );
	confirm->setPlaceholderText( tr( "Повторите пароль" ) );
	form->addRow( tr( "Пароль:" ), password );
	form->addRow( tr( "Повтор:" ), confirm );
	layout->addLayout( form );

	auto* buttons = new QDialogButtonBox( QDialogButtonBox::Ok | QDialogButtonBox::Cancel, &dialog );
	layout->addWidget( buttons );
	QObject::connect( buttons, &QDialogButtonBox::accepted, &dialog, &QDialog::accept );
	QObject::connect( buttons, &QDialogButtonBox::rejected, &dialog, &QDialog::reject );

	password->setFocus();

	while( true )
	{
		if( dialog.exec() != QDialog::Accepted )
		{
			return false;
		}

		if( password->text().length() < 4 )
		{
			QMessageBox::warning( &dialog, tr( "Veyon Master" ), tr( "Пароль должен быть не короче 4 символов." ) );
			continue;
		}

		if( password->text() != confirm->text() )
		{
			QMessageBox::warning( &dialog, tr( "Veyon Master" ), tr( "Пароли не совпадают." ) );
			continue;
		}

		break;
	}

	if( settings.isWritable() == false )
	{
		QMessageBox::critical( nullptr, tr( "Veyon Master" ),
							   tr( "Не удалось сохранить пароль: нужны права администратора.\n"
								   "Запустите Veyon Master от имени администратора один раз или задайте пароль в конфигураторе." ) );
		return false;
	}

	settings.setValue( QStringLiteral( "MasterPassword" ), MasterLockSettings::encodePassword( password->text() ) );
	settings.setValue( QStringLiteral( "MasterPasswordEnabled" ), 1 );
	settings.sync();

	if( settings.status() != QSettings::NoError )
	{
		QMessageBox::critical( nullptr, tr( "Veyon Master" ),
							   tr( "Не удалось записать пароль в реестр. Запустите Veyon Master от имени администратора." ) );
		return false;
	}

	return true;
}



bool NetGuardMasterLockPlugin::askPassword()
{
	const int maxAttempts = MasterLockSettings::maxAttempts();

	for( int attempt = 0; maxAttempts == 0 || attempt < maxAttempts; ++attempt )
	{
		QDialog dialog;
		dialog.setWindowTitle( tr( "Veyon Master — пароль" ) );
		dialog.setWindowFlag( Qt::WindowStaysOnTopHint, true );
		dialog.resize( 520, 190 );

		auto* layout = new QVBoxLayout( &dialog );
		auto* info = new QLabel( tr( "Veyon Master защищён паролем. Введите пароль для запуска." ), &dialog );
		info->setWordWrap( true );
		layout->addWidget( info );

		auto* password = new PasswordField( &dialog );
		password->setPlaceholderText( tr( "Пароль" ) );
		layout->addWidget( password );

		if( attempt > 0 )
		{
			const QString warningText = maxAttempts > 0
				? tr( "Неверный пароль. Осталось попыток: %1" ).arg( maxAttempts - attempt )
				: tr( "Неверный пароль. Попробуйте снова." );
			auto* warning = new QLabel( warningText, &dialog );
			warning->setStyleSheet( QStringLiteral( "color: #b00020;" ) );
			layout->addWidget( warning );
		}

		auto* buttons = new QDialogButtonBox( QDialogButtonBox::Ok | QDialogButtonBox::Cancel, &dialog );
		layout->addWidget( buttons );
		QObject::connect( buttons, &QDialogButtonBox::accepted, &dialog, &QDialog::accept );
		QObject::connect( buttons, &QDialogButtonBox::rejected, &dialog, &QDialog::reject );

		password->setFocus();

		if( dialog.exec() != QDialog::Accepted )
		{
			return false;
		}

		if( MasterLockSettings::verifyPassword( password->text() ) )
		{
			return true;
		}
	}

	return false;
}



void NetGuardMasterLockPlugin::deny()
{
	QMessageBox::critical( nullptr, tr( "Veyon Master" ),
						   tr( "Запуск Veyon Master заблокирован: пароль не подтверждён." ) );

	std::_Exit( 1 );
}
