#include "NetGuardFilesSettings.h"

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
}

namespace NetGuardFilesSettings
{
QString settingsPath()
{
	return valuePath();
}



bool buttonEnabled()
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	return settings.value( QStringLiteral( "FilesButtonEnabled" ), 1 ).toBool();
}



bool setButtonEnabled( bool enabled )
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "FilesButtonEnabled" ), enabled ? 1 : 0 );
	settings.sync();
	return settings.status() == QSettings::NoError;
}



QString defaultDestination()
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	const QString destination = settings.value( QStringLiteral( "FilesDefaultDestination" ), QStringLiteral( "C:\\Exchange" ) ).toString().trimmed();
	return destination.isEmpty() ? QStringLiteral( "C:\\Exchange" ) : destination;
}



bool setDefaultDestination( const QString& destination )
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "FilesDefaultDestination" ), destination.trimmed() );
	settings.sync();
	return settings.status() == QSettings::NoError;
}



int maxParallel()
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	const int value = settings.value( QStringLiteral( "FilesMaxParallel" ), 8 ).toInt();
	return qBound( 1, value, 16 );
}



bool setMaxParallel( int maxParallel )
{
	QSettings settings( valuePath(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "FilesMaxParallel" ), qBound( 1, maxParallel, 16 ) );
	settings.sync();
	return settings.status() == QSettings::NoError;
}
}
