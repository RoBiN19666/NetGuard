#pragma once

#include <QString>

namespace NetGuardBlockSettings
{
QString settingsPath();

bool buttonsEnabled();
bool setButtonsEnabled( bool enabled );
bool statusEnabled();
bool setStatusEnabled( bool enabled );
}
