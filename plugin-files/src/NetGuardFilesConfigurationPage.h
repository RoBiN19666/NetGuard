#pragma once

#include "ConfigurationPage.h"

class QCheckBox;
class QLabel;
class QLineEdit;
class QSpinBox;

class NetGuardFilesConfigurationPage : public ConfigurationPage
{
	Q_OBJECT

public:
	explicit NetGuardFilesConfigurationPage( QWidget* parent = nullptr );

	void resetWidgets() override;
	void connectWidgetsToProperties() override;
	void applyConfiguration() override;

private:
	void updateStatus();

	QCheckBox* m_buttonEnabled{nullptr};
	QLineEdit* m_destination{nullptr};
	QSpinBox* m_maxParallel{nullptr};
	QLabel* m_status{nullptr};
};
