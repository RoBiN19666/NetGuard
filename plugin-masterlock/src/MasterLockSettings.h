#pragma once

#include <QString>

namespace MasterLockSettings
{
QString settingsPath();

bool isEnabled();
bool setEnabled( bool enabled );
bool hasPassword();
int maxAttempts();
bool setMaxAttempts( int attempts );
bool setPassword( const QString& password, QString* error = nullptr );
void clearPassword();
bool verifyPassword( const QString& password );

QString encodePassword( const QString& password );
}
