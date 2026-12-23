#pragma once

#include "ConfigurationPage.h"

class QCheckBox;
class QLabel;
class QSpinBox;
class PasswordField;

class MasterLockConfigurationPage : public ConfigurationPage
{
	Q_OBJECT

public:
	explicit MasterLockConfigurationPage( QWidget* parent = nullptr );

	void resetWidgets() override;
	void connectWidgetsToProperties() override;
	void applyConfiguration() override;

private:
	void updateStatus();

	QCheckBox* m_enabled{nullptr};
	PasswordField* m_password{nullptr};
	PasswordField* m_confirm{nullptr};
	QCheckBox* m_limitAttempts{nullptr};
	QSpinBox* m_maxAttempts{nullptr};
	QLabel* m_status{nullptr};
};
