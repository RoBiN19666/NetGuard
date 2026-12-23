/*
 * NetGuard Files Veyon plugin - fast file distribution through the Veyon service
 * Copyright (C) 2026 NetGuard
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 */

#include "NetGuardFilesPlugin.h"

#include <QDebug>

#include "FileReceiver.h"
#include "FileTransferDialog.h"
#include "NetGuardFilesConfigurationPage.h"
#include "NetGuardFilesSettings.h"
#include "FileTransferProtocol.h"
#include "VeyonMasterInterface.h"
#include "VeyonServerInterface.h"
#include "ComputerControlInterface.h"
#include "FeatureMessage.h"

NetGuardFilesPlugin::NetGuardFilesPlugin( QObject* parent ) :
	QObject( parent ),
	m_filesFeature( Feature( QStringLiteral( "NetGuardFiles" ),
							 Feature::Flag::Action | Feature::Flag::Master | Feature::Flag::Service,
							 Feature::Uid( QStringLiteral( "{b2c3d4e5-1111-4a2b-9c3d-000000000010}" ) ),
							 Feature::Uid(),
							 tr( "Передать файлы" ), {},
							 tr( "Быстрая передача файлов на выбранные компьютеры через службу Veyon." ),
							 QStringLiteral( ":/netguardfiles/files.png" ) ) ),
	m_features()
{
	if( NetGuardFilesSettings::buttonEnabled() )
	{
		m_features.append( m_filesFeature );
	}
}



Plugin::Uid NetGuardFilesPlugin::uid() const
{
	return Plugin::Uid( QStringLiteral( "{00000000-0000-0000-0000-000000000002}" ) );
}



QVersionNumber NetGuardFilesPlugin::version() const
{
	return QVersionNumber( 1, 1 );
}



QString NetGuardFilesPlugin::name() const
{
	return QStringLiteral( "NetGuardFiles" );
}



QString NetGuardFilesPlugin::description() const
{
	return tr( "Быстрая передача файлов через службу Veyon" );
}



QString NetGuardFilesPlugin::vendor() const
{
	return QStringLiteral( "NetGuard" );
}



QString NetGuardFilesPlugin::copyright() const
{
	return QStringLiteral( "NetGuard" );
}



const FeatureList& NetGuardFilesPlugin::featureList() const
{
	return m_features;
}



bool NetGuardFilesPlugin::controlFeature( Feature::Uid featureUid,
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



bool NetGuardFilesPlugin::startFeature( VeyonMasterInterface& master,
										const Feature& feature,
										const ComputerControlInterfaceList& computerControlInterfaces )
{
	if( feature.uid() != m_filesFeature.uid() )
	{
		return false;
	}

	FileTransferDialog dialog( master.mainWindow(), computerControlInterfaces, m_filesFeature.uid() );
	dialog.exec();
	return true;
}



bool NetGuardFilesPlugin::handleFeatureMessage( VeyonServerInterface& server,
											   const MessageContext& messageContext,
											   const FeatureMessage& message )
{
	Q_UNUSED( server )
	Q_UNUSED( messageContext )

	if( message.featureUid() != m_filesFeature.uid() ||
		message.command() != FileTransferProtocol::Prepare )
	{
		return false;
	}

	const QString token = message.argument( FileTransferProtocol::Token ).toString();
	const QString destination = message.argument( FileTransferProtocol::Destination ).toString();

	if( token.isEmpty() || destination.isEmpty() )
	{
		qWarning() << "NetGuard Files: prepare message without token or destination";
		return false;
	}

	if( m_receiver == nullptr )
	{
		m_receiver = new FileReceiver( this );
	}

	if( m_receiver->ensureListening( FileTransferProtocol::Port ) == false )
	{
		return false;
	}

	m_receiver->addSession( token, destination );
	qInfo() << "NetGuard Files: prepared transfer to" << destination;
	return true;
}



ConfigurationPage* NetGuardFilesPlugin::createConfigurationPage()
{
	return new NetGuardFilesConfigurationPage;
}
