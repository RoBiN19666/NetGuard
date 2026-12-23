#pragma once

#include "ConfigurationPage.h"

class QCheckBox;
class QLabel;

class NetGuardBlockConfigurationPage : public ConfigurationPage
{
	Q_OBJECT

public:
	explicit NetGuardBlockConfigurationPage( QWidget* parent = nullptr );

	void resetWidgets() override;
	void connectWidgetsToProperties() override;
	void applyConfiguration() override;

private:
	void updateStatus();

	QCheckBox* m_buttonsEnabled{nullptr};
	QCheckBox* m_statusEnabled{nullptr};
	QLabel* m_status{nullptr};
};
