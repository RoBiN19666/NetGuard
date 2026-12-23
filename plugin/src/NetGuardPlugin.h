/*
 * NetGuard Veyon plugin - native Veyon buttons for blocking internet access
 * Copyright (C) 2026 NetGuard
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 */

#pragma once

#include <QObject>
#include <QVersionNumber>

#include "ConfigurationPagePluginInterface.h"
#include "Feature.h"
#include "FeatureProviderInterface.h"
#include "PluginInterface.h"

class NetGuardPlugin : public QObject,
					   public FeatureProviderInterface,
					   public PluginInterface,
					   public ConfigurationPagePluginInterface
{
	Q_OBJECT
	Q_PLUGIN_METADATA(IID "io.veyon.Veyon.Plugins.NetGuard")
	Q_INTERFACES(PluginInterface FeatureProviderInterface ConfigurationPagePluginInterface)

public:
	explicit NetGuardPlugin( QObject* parent = nullptr );
	~NetGuardPlugin() override = default;

	Plugin::Uid uid() const override;
	QVersionNumber version() const override;
	QString name() const override;
	QString description() const override;
	QString vendor() const override;
	QString copyright() const override;

	const FeatureList& featureList() const override;

	bool controlFeature( Feature::Uid featureUid, Operation operation, const QVariantMap& arguments,
						 const ComputerControlInterfaceList& computerControlInterfaces ) override;

	bool handleFeatureMessage( VeyonServerInterface& server,
							   const MessageContext& messageContext,
							   const FeatureMessage& message ) override;

	bool isFeatureActive( VeyonServerInterface& server, Feature::Uid featureUid ) const override;

	ConfigurationPage* createConfigurationPage() override;

private:
	void applyBlock();
	void applyUnblock();
	bool runNetsh( const QStringList& arguments );

	void setBlockedState( bool blocked );
	bool blockedState() const;
	static QString stateRegistryKey();

	Feature m_blockFeature;
	Feature m_unblockFeature;
	Feature m_statusFeature;
	FeatureList m_features;
};
