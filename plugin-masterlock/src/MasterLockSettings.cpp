#include "MasterLockSettings.h"

#include <QCryptographicHash>
#include <QRandomGenerator>
#include <QSettings>

namespace
{
constexpr int PasswordIterations = 100000;

QByteArray makeSalt()
{
	QByteArray salt;
	for( int i = 0; i < 4; ++i )
	{
		const quint32 value = QRandomGenerator::system()->generate();
		salt.append( reinterpret_cast<const char*>( &value ), sizeof( value ) );
	}
	return salt;
}

QByteArray deriveHash( const QString& password, const QByteArray& salt )
{
	QByteArray value = salt + password.toUtf8();

	for( int i = 0; i < PasswordIterations; ++i )
	{
		QByteArray block = value;
		block.append( salt );
		value = QCryptographicHash::hash( block, QCryptographicHash::Sha256 );
	}

	return value;
}
}

namespace MasterLockSettings
{
QString settingsPath()
{
	const QString overridePath = qEnvironmentVariable( "NETGUARD_MASTERLOCK_SETTINGS" );
	if( overridePath.isEmpty() == false )
	{
		return overridePath;
	}

	return QStringLiteral( "HKEY_LOCAL_MACHINE\\SOFTWARE\\NetGuard" );
}



bool isEnabled()
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );

	if( settings.contains( QStringLiteral( "MasterPasswordEnabled" ) ) )
	{
		return settings.value( QStringLiteral( "MasterPasswordEnabled" ) ).toBool();
	}

	return true;
}



bool setEnabled( bool enabled )
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "MasterPasswordEnabled" ), enabled ? 1 : 0 );
	settings.sync();
	return settings.status() == QSettings::NoError;
}



bool hasPassword()
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	return settings.value( QStringLiteral( "MasterPassword" ) ).toString().isEmpty() == false;
}



QString encodePassword( const QString& password )
{
	const QByteArray salt = makeSalt();
	const QByteArray hash = deriveHash( password, salt );
	return QString::fromLatin1( salt.toHex() ) + QLatin1Char( ':' ) + QString::fromLatin1( hash.toHex() );
}



int maxAttempts()
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	const int attempts = settings.value( QStringLiteral( "MasterPasswordMaxAttempts" ), 0 ).toInt();
	return qBound( 0, attempts, 100 );
}



bool setMaxAttempts( int attempts )
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "MasterPasswordMaxAttempts" ), qBound( 0, attempts, 100 ) );
	settings.sync();
	return settings.status() == QSettings::NoError;
}

bool setPassword( const QString& password, QString* error )
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	settings.setValue( QStringLiteral( "MasterPassword" ), encodePassword( password ) );
	settings.setValue( QStringLiteral( "MasterPasswordEnabled" ), 1 );
	settings.sync();

	if( settings.status() != QSettings::NoError )
	{
		if( error != nullptr )
		{
			*error = QStringLiteral( "Не удалось записать пароль в реестр. Запустите от администратора." );
		}
		return false;
	}

	return true;
}



void clearPassword()
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	settings.remove( QStringLiteral( "MasterPassword" ) );
	settings.sync();
}



bool verifyPassword( const QString& password )
{
	QSettings settings( settingsPath(), QSettings::NativeFormat );
	const QString stored = settings.value( QStringLiteral( "MasterPassword" ) ).toString();
	if( stored.isEmpty() )
	{
		return false;
	}

	const int separator = stored.indexOf( QLatin1Char( ':' ) );
	if( separator <= 0 )
	{
		return false;
	}

	const QByteArray salt = QByteArray::fromHex( stored.left( separator ).toLatin1() );
	const QByteArray expected = QByteArray::fromHex( stored.mid( separator + 1 ).toLatin1() );
	if( salt.isEmpty() || expected.isEmpty() )
	{
		return false;
	}

	const QByteArray actual = deriveHash( password, salt );
	if( actual.size() != expected.size() )
	{
		return false;
	}

	unsigned char difference = 0;
	for( int i = 0; i < actual.size(); ++i )
	{
		difference |= static_cast<unsigned char>( actual.at( i ) ^ expected.at( i ) );
	}

	return difference == 0;
}
}
