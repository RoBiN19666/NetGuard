/*
 * NetGuard Files Veyon plugin - fast file distribution through the Veyon service
 * Copyright (C) 2026 NetGuard
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 */

#pragma once

#include <QObject>
#include <QVersionNumber>

#include "ConfigurationPagePluginInterface.h"
#include "Feature.h"
#include "FeatureProviderInterface.h"
#include "PluginInterface.h"

class FileReceiver;

class NetGuardFilesPlugin : public QObject,
							public FeatureProviderInterface,
							public PluginInterface,
							public ConfigurationPagePluginInterface
{
	Q_OBJECT
	Q_PLUGIN_METADATA(IID "io.veyon.Veyon.Plugins.NetGuardFiles")
	Q_INTERFACES(PluginInterface FeatureProviderInterface ConfigurationPagePluginInterface)

public:
	explicit NetGuardFilesPlugin( QObject* parent = nullptr );
	~NetGuardFilesPlugin() override = default;

	Plugin::Uid uid() const override;
	QVersionNumber version() const override;
	QString name() const override;
	QString description() const override;
	QString vendor() const override;
	QString copyright() const override;

	const FeatureList& featureList() const override;

	bool controlFeature( Feature::Uid featureUid, Operation operation, const QVariantMap& arguments,
						 const ComputerControlInterfaceList& computerControlInterfaces ) override;

	bool startFeature( VeyonMasterInterface& master, const Feature& feature,
					   const ComputerControlInterfaceList& computerControlInterfaces ) override;

	bool handleFeatureMessage( VeyonServerInterface& server,
							   const MessageContext& messageContext,
							   const FeatureMessage& message ) override;

	ConfigurationPage* createConfigurationPage() override;

private:
	const Feature m_filesFeature;
	FeatureList m_features;
	FileReceiver* m_receiver{nullptr};
};
