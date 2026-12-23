/*
 * NetGuard Master Lock - password protection for Veyon Master
 * Copyright (C) 2026 NetGuard
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 */

#pragma once

#include <QObject>

#include "ConfigurationPagePluginInterface.h"
#include "Feature.h"
#include "FeatureProviderInterface.h"
#include "PluginInterface.h"

class QSettings;

class NetGuardMasterLockPlugin : public QObject,
								 public PluginInterface,
								 public FeatureProviderInterface,
								 public ConfigurationPagePluginInterface
{
	Q_OBJECT
	Q_PLUGIN_METADATA(IID "io.veyon.Veyon.Plugins.NetGuardMasterLock")
	Q_INTERFACES(PluginInterface FeatureProviderInterface ConfigurationPagePluginInterface)

public:
	explicit NetGuardMasterLockPlugin( QObject* parent = nullptr );
	~NetGuardMasterLockPlugin() override = default;

	Plugin::Uid uid() const override;
	QVersionNumber version() const override;
	QString name() const override;
	QString description() const override;
	QString vendor() const override;
	QString copyright() const override;

	const FeatureList& featureList() const override;

	bool controlFeature( Feature::Uid featureUid, Operation operation, const QVariantMap& arguments,
						 const ComputerControlInterfaceList& computerControlInterfaces ) override;

	ConfigurationPage* createConfigurationPage() override;

private:
	void gate();
	bool setupPassword( QSettings& settings );
	bool askPassword();
	void deny();

	FeatureList m_features;
};
