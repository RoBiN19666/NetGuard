#pragma once

#include <QString>

namespace NetGuardFilesSettings
{
QString settingsPath();

bool buttonEnabled();
bool setButtonEnabled( bool enabled );

QString defaultDestination();
bool setDefaultDestination( const QString& destination );

int maxParallel();
bool setMaxParallel( int maxParallel );
}
