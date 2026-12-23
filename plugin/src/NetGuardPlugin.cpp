/*
 * NetGuard Veyon plugin - native Veyon buttons for blocking internet access
 * Copyright (C) 2026 NetGuard
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 */

#include "NetGuardPlugin.h"

#include <QTimer>
#include <QProcess>
#include <QDir>
#include <QSettings>
#include <QDebug>

#include "VeyonServerInterface.h"
#include "ComputerControlInterface.h"
#include "VeyonCore.h"
#include "BuiltinFeatures.h"
#include "MonitoringMode.h"

#include "NetGuardBlockConfigurationPage.h"
#include "NetGuardBlockSettings.h"

NetGuardPlugin::NetGuardPlugin( QObject* parent ) :
	QObject( parent ),
	m_blockFeature( Feature( QStringLiteral( "NetGuardBlock" ),
							 Feature::Flag::Action | Feature::Flag::AllComponents,
							 Feature::Uid( QStringLiteral( "{a1b2c3d4-1111-4a2b-9c3d-000000000001}" ) ),
							 Feature::Uid(),
							 tr( "Выключить интернет" ), {},
							 tr( "Заблокировать выход в интернет на выбранных компьютерах, сохранив локальную сеть." ),
							 QStringLiteral( ":/netguard/block.png" ) ) ),
	m_unblockFeature( Feature( QStringLiteral( "NetGuardUnblock" ),
							   Feature::Flag::Action | Feature::Flag::AllComponents,
							   Feature::Uid( QStringLiteral( "{a1b2c3d4-1111-4a2b-9c3d-000000000002}" ) ),
							   Feature::Uid(),
							   tr( "Включить интернет" ), {},
							   tr( "Разблокировать выход в интернет на выбранных компьютерах." ),
							   QStringLiteral( ":/netguard/unblock.png" ) ) ),
	m_statusFeature( Feature( QStringLiteral( "NetGuardStatus" ),
							  Feature::Flag::Meta | Feature::Flag::Master,
							  Feature::Uid( QStringLiteral( "{a1b2c3d4-1111-4a2b-9c3d-000000000003}" ) ),
							  Feature::Uid(),
							  tr( "Интернет отключён" ), {},
							  tr( "Индикатор: на компьютере действует блокировка интернета." ),
							  QStringLiteral( ":/netguard/block.png" ) ) ),
	m_features()
{
	if( NetGuardBlockSettings::buttonsEnabled() )
	{
		m_features.append( m_blockFeature );
		m_features.append( m_unblockFeature );
	}

	if( NetGuardBlockSettings::statusEnabled() )
	{
		m_features.append( m_statusFeature );
	}
}



Plugin::Uid NetGuardPlugin::uid() const
{
	return Plugin::Uid( QStringLiteral( "{00000000-0000-0000-0000-000000000001}" ) );
}



QVersionNumber NetGuardPlugin::version() const
{
	return QVersionNumber( 1, 0 );
}



QString NetGuardPlugin::name() const
{
	return QStringLiteral( "NetGuard" );
}



QString NetGuardPlugin::description() const
{
	return tr( "Блокировка интернета с сохранением локальной сети" );
}



QString NetGuardPlugin::vendor() const
{
	return QStringLiteral( "NetGuard" );
}



QString NetGuardPlugin::copyright() const
{
	return QStringLiteral( "NetGuard" );
}



const FeatureList& NetGuardPlugin::featureList() const
{
	return m_features;
}



bool NetGuardPlugin::controlFeature( Feature::Uid featureUid,
									 Operation operation,
									 const QVariantMap& arguments,
									 const ComputerControlInterfaceList& computerControlInterfaces )
{
	Q_UNUSED( arguments )

	if( operation != Operation::Start )
	{
		return false;
	}

	if( featureUid == m_blockFeature.uid() || featureUid == m_unblockFeature.uid() )
	{
		sendFeatureMessage( FeatureMessage( featureUid, FeatureMessage::DefaultCommand ), computerControlInterfaces );

		if( VeyonCore::component() == VeyonCore::Component::Master &&
			NetGuardBlockSettings::statusEnabled() )
		{
			// Veyon polls active features only at the configured monitoring update
			// interval. Query the new state explicitly so the status indicator
			// does not lag behind the button click.
			for( int delay : { 800, 2000, 4000, 8000 } )
			{
				QTimer::singleShot( delay, this, [computerControlInterfaces]() {
					VeyonCore::builtinFeatures().monitoringMode().queryActiveFeatures( computerControlInterfaces );
				} );
			}
		}

		return true;
	}

	return false;
}



bool NetGuardPlugin::handleFeatureMessage( VeyonServerInterface& server,
										   const MessageContext& messageContext,
										   const FeatureMessage& message )
{
	Q_UNUSED( server )
	Q_UNUSED( messageContext )

	if( message.featureUid() == m_blockFeature.uid() )
	{
		applyBlock();
		return true;
	}

	if( message.featureUid() == m_unblockFeature.uid() )
	{
		applyUnblock();
		return true;
	}

	return false;
}



bool NetGuardPlugin::isFeatureActive( VeyonServerInterface& server, Feature::Uid featureUid ) const
{
	Q_UNUSED( server )

	if( featureUid != m_statusFeature.uid() )
	{
		return false;
	}

	return blockedState();
}



ConfigurationPage* NetGuardPlugin::createConfigurationPage()
{
	return new NetGuardBlockConfigurationPage;
}



void NetGuardPlugin::applyBlock()
{
	qInfo() << "NetGuard: blocking internet access";

	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v4" ) } );
	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v6" ) } );
	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=BlockInternet" ) } );
	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=BlockInternetV6" ) } );

	const bool ipv4 = runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "add" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v4" ),
				QStringLiteral( "dir=out" ), QStringLiteral( "action=block" ), QStringLiteral( "profile=any" ),
				QStringLiteral( "enable=yes" ), QStringLiteral( "description=NetGuard: block internet access, keep LAN" ),
				QStringLiteral( "remoteip=1.0.0.0-9.255.255.255,11.0.0.0-126.255.255.255,128.0.0.0-169.253.255.255,169.255.0.0-172.15.255.255,172.32.0.0-192.167.255.255,192.169.0.0-223.255.255.255" ) } );

	const bool ipv6 = runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "add" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v6" ),
				QStringLiteral( "dir=out" ), QStringLiteral( "action=block" ), QStringLiteral( "profile=any" ),
				QStringLiteral( "enable=yes" ), QStringLiteral( "description=NetGuard: block internet access, keep LAN" ),
				QStringLiteral( "remoteip=2000::/3,64:ff9b::/96,64:ff9b:1::/48" ) } );

	if( ipv4 || ipv6 )
	{
		if( ipv4 == false )
		{
			qWarning() << "NetGuard: IPv4 blocking rule could not be applied";
		}
		if( ipv6 == false )
		{
			qWarning() << "NetGuard: IPv6 blocking rule could not be applied; IPv4 blocking remains active";
		}
		setBlockedState( true );
	}
	else
	{
		qWarning() << "NetGuard: blocking rules could not be applied";
		runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
					QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v4" ) } );
		runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
					QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v6" ) } );
		setBlockedState( false );
	}
}



void NetGuardPlugin::applyUnblock()
{
	qInfo() << "NetGuard: unblocking internet access";

	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v4" ) } );
	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=NetGuard-Block-Internet-v6" ) } );
	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=BlockInternet" ) } );
	runNetsh( { QStringLiteral( "advfirewall" ), QStringLiteral( "firewall" ), QStringLiteral( "delete" ),
				QStringLiteral( "rule" ), QStringLiteral( "name=BlockInternetV6" ) } );

	setBlockedState( false );
}



bool NetGuardPlugin::runNetsh( const QStringList& arguments )
{
	if( qEnvironmentVariableIsSet( "NETGUARD_PLUGIN_DRY_RUN" ) )
	{
		qInfo() << "NetGuard dry-run: netsh" << arguments;
		return true;
	}

	QString netshPath = qEnvironmentVariable( "NETGUARD_NETSH_PATH" );
	if( netshPath.isEmpty() )
	{
		netshPath = QDir::toNativeSeparators( qEnvironmentVariable( "SystemRoot" ) + QStringLiteral( "/System32/netsh.exe" ) );
	}

	QProcess process;
	process.setProgram( netshPath );
	process.setArguments( arguments );
	process.start();

	if( process.waitForFinished( 30000 ) == false )
	{
		qWarning() << "NetGuard: netsh timed out";
		process.kill();
		return false;
	}

	if( process.exitCode() != 0 )
	{
		qWarning() << "NetGuard: netsh failed with" << process.exitCode()
				   << process.readAllStandardError() << process.readAllStandardOutput();
		return false;
	}

	return true;
}



void NetGuardPlugin::setBlockedState( bool blocked )
{
	QSettings settings( stateRegistryKey(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "Blocked" ), blocked ? 1 : 0 );
	settings.sync();

	if( settings.status() != QSettings::NoError )
	{
		qWarning() << "NetGuard: could not write state to" << stateRegistryKey();
	}
}



bool NetGuardPlugin::blockedState() const
{
	QSettings settings( stateRegistryKey(), QSettings::NativeFormat );
	return settings.value( QStringLiteral( "Blocked" ), 0 ).toInt() != 0;
}



QString NetGuardPlugin::stateRegistryKey()
{
	const QString overrideKey = qEnvironmentVariable( "NETGUARD_STATE_REGISTRY" );
	if( overrideKey.isEmpty() == false )
	{
		return overrideKey;
	}

	return QStringLiteral( "HKEY_LOCAL_MACHINE\\SOFTWARE\\NetGuard" );
}
