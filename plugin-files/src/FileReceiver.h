#pragma once

#include <QObject>
#include <QDateTime>
#include <QHash>
#include <QString>

class QTcpServer;

class FileReceiver : public QObject
{
public:
	explicit FileReceiver( QObject* parent = nullptr );

	bool ensureListening( quint16 port );
	void addSession( const QString& token, const QString& destination );
	bool takeSession( const QString& token, QString& destination );

private:
	struct Session
	{
		QString destination;
		QDateTime expiry;
	};

	void onNewConnection();

	QTcpServer* m_server{nullptr};
	QHash<QString, Session> m_sessions;
};
