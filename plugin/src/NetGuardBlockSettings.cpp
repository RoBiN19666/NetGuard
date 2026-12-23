#include "NetGuardBlockSettings.h"

#include <QSettings>

namespace
{
QString valuePath()
{
	const QString overridePath = qEnvironmentVariable( "NETGUARD_SETTINGS" );
	if( overridePath.isEmpty() == false )
	{
		return overridePath;
	}

	return QStringLiteral( "HKEY_LOCAL_MACHINE\\SOFTWARE\\NetGuard" );
}

bool readBool( const QString& name )
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	return settings.value( name, 1 ).toBool();
}

bool writeBool( const QString& name, bool value )
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	settings.setValue( name, value ? 1 : 0 );
	settings.sync();
	return settings.status() == QSettings::NoError;
}
}

namespace NetGuardBlockSettings
{
QString settingsPath()
{
	return valuePath();
}



bool buttonsEnabled()
{
	return readBool( QStringLiteral( "BlockButtonsEnabled" ) );
}



bool setButtonsEnabled( bool enabled )
{
	return writeBool( QStringLiteral( "BlockButtonsEnabled" ), enabled );
}



bool statusEnabled()
{
	return readBool( QStringLiteral( "StatusIndicatorEnabled" ) );
}



bool setStatusEnabled( bool enabled )
{
	return writeBool( QStringLiteral( "StatusIndicatorEnabled" ), enabled );
}
}
