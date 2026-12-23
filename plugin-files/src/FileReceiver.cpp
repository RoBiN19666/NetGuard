#include "FileReceiver.h"

#include <QDir>
#include <QHostAddress>
#include <QStringList>
#include <QFile>
#include <QFileInfo>
#include <QTcpServer>
#include <QTcpSocket>
#include <QDebug>

namespace
{
bool safeRelativePath( const QString& destination, const QString& relative, QString& fullPath )
{
	if( QDir::isAbsolutePath( destination ) == false )
	{
		return false;
	}

	QString normalized = relative;
	normalized.replace( QLatin1Char( '\\' ), QLatin1Char( '/' ) );

	if( normalized.startsWith( QLatin1Char( '/' ) ) || normalized.contains( QLatin1Char( ':' ) ) )
	{
		return false;
	}

	const QStringList parts = normalized.split( QLatin1Char( '/' ), Qt::SkipEmptyParts );
	if( parts.isEmpty() )
	{
		return false;
	}

	for( const QString& part : parts )
	{
		if( part == QLatin1String( ".." ) || part == QLatin1String( "." ) )
		{
			return false;
		}
	}

	fullPath = QDir( destination ).filePath( parts.join( QLatin1Char( '/' ) ) );
	return true;
}
}

class ReceiverConnection : public QObject
{
public:
	ReceiverConnection( QTcpSocket* socket, FileReceiver* receiver ) :
		QObject( socket ),
		m_socket( socket ),
		m_receiver( receiver )
	{
		connect( m_socket, &QTcpSocket::readyRead, this, [this]() { onReadyRead(); } );
		connect( m_socket, &QTcpSocket::disconnected, this, [this]() { onDisconnected(); } );
	}

private:
	enum class State
	{
		Hello,
		Header,
		Data,
		Done
	};

	void onReadyRead()
	{
		m_buffer.append( m_socket->readAll() );
		process();
	}

	void onDisconnected()
	{
		closeFile( true );
		deleteLater();
	}

	void process()
	{
		while( true )
		{
			if( m_state == State::Data )
			{
				if( m_remaining > 0 && m_buffer.isEmpty() )
				{
					return;
				}

				const qint64 count = qMin<qint64>( m_buffer.size(), m_remaining );
				if( count > 0 )
				{
					if( m_file.write( m_buffer.constData(), count ) != count )
					{
						fail( QStringLiteral( "Не удалось записать файл" ) );
						return;
					}

					m_buffer.remove( 0, static_cast<int>( count ) );
					m_remaining -= count;
				}

				if( m_remaining == 0 )
				{
					m_file.close();
					m_fileOpen = false;
					m_fileComplete = true;
					sendLine( QStringLiteral( "OK" ) );

					if( m_buffer.isEmpty() )
					{
						m_state = State::Header;
						return;
					}

					m_state = State::Header;
				}
				else
				{
					return;
				}
			}

			const int newline = m_buffer.indexOf( '\n' );
			if( newline < 0 )
			{
				return;
			}

			const QByteArray rawLine = m_buffer.left( newline ).trimmed();
			m_buffer.remove( 0, newline + 1 );

			if( m_state == State::Hello )
			{
				if( rawLine.startsWith( "HELLO " ) == false )
				{
					fail( QStringLiteral( "Ожидалось HELLO" ) );
					return;
				}

				const QString token = QString::fromUtf8( rawLine.mid( 6 ) ).trimmed();
				if( m_receiver->takeSession( token, m_destination ) == false )
				{
					fail( QStringLiteral( "Неверный или просроченный токен" ) );
					return;
				}

				if( QDir::isAbsolutePath( m_destination ) == false )
				{
					fail( QStringLiteral( "Некорректная папка назначения" ) );
					return;
				}

				sendLine( QStringLiteral( "OK" ) );
				m_state = State::Header;
				continue;
			}

			if( m_state == State::Header )
			{
				if( rawLine == "DONE" )
				{
					sendLine( QStringLiteral( "OK" ) );
					m_state = State::Done;
					m_socket->disconnectFromHost();
					return;
				}

				if( rawLine.startsWith( "FILE " ) == false )
				{
					fail( QStringLiteral( "Ожидалось FILE" ) );
					return;
				}

				const QList<QByteArray> parts = rawLine.split( ' ' );
				if( parts.size() < 3 )
				{
					fail( QStringLiteral( "Некорректный заголовок файла" ) );
					return;
				}

				const QString relative = QString::fromUtf8( QByteArray::fromBase64( parts.at( 1 ) ) );
				bool sizeOk = false;
				const qint64 size = parts.at( 2 ).toLongLong( &sizeOk );
				if( sizeOk == false || size < 0 )
				{
					fail( QStringLiteral( "Некорректный размер файла" ) );
					return;
				}

				QString fullPath;
				if( safeRelativePath( m_destination, relative, fullPath ) == false )
				{
					fail( QStringLiteral( "Некорректный путь файла" ) );
					return;
				}

				QDir().mkpath( QFileInfo( fullPath ).absolutePath() );

				m_file.setFileName( fullPath );
				if( m_file.open( QIODevice::WriteOnly | QIODevice::Truncate ) == false )
				{
					fail( QStringLiteral( "Не удалось открыть файл: " ) + fullPath );
					return;
				}

				m_fileOpen = true;
				m_fileComplete = false;
				m_remaining = size;
				sendLine( QStringLiteral( "OK" ) );

				if( size == 0 )
				{
					m_file.close();
					m_fileOpen = false;
					m_fileComplete = true;
					sendLine( QStringLiteral( "OK" ) );
					m_state = State::Header;
				}
				else
				{
					m_state = State::Data;
				}

				continue;
			}

			return;
		}
	}

	void closeFile( bool remove )
	{
		if( m_fileOpen )
		{
			m_file.close();
			m_fileOpen = false;
		}

		if( remove && m_fileComplete == false && m_file.fileName().isEmpty() == false )
		{
			QFile::remove( m_file.fileName() );
		}
	}

	void fail( const QString& message )
	{
		qWarning() << "NetGuard Files receiver:" << message;
		closeFile( true );
		sendLine( QStringLiteral( "ERR " ) + message );
		m_state = State::Done;
		m_socket->disconnectFromHost();
	}

	void sendLine( const QString& line )
	{
		m_socket->write( line.toUtf8() + '\n' );
		m_socket->flush();
	}

	QTcpSocket* m_socket;
	FileReceiver* m_receiver;
	QFile m_file;
	QString m_destination;
	QByteArray m_buffer;
	qint64 m_remaining{0};
	State m_state{State::Hello};
	bool m_fileOpen{false};
	bool m_fileComplete{false};
};

FileReceiver::FileReceiver( QObject* parent ) :
	QObject( parent )
{
}

bool FileReceiver::ensureListening( quint16 port )
{
	if( m_server != nullptr )
	{
		return m_server->isListening();
	}

	m_server = new QTcpServer( this );
	connect( m_server, &QTcpServer::newConnection, this, [this]() { onNewConnection(); } );

	if( m_server->listen( QHostAddress::Any, port ) == false )
	{
		qWarning() << "NetGuard Files: cannot listen on TCP" << port << m_server->errorString();
		m_server->deleteLater();
		m_server = nullptr;
		return false;
	}

	qInfo() << "NetGuard Files: receiver listening on TCP" << port;
	return true;
}

void FileReceiver::addSession( const QString& token, const QString& destination )
{
	const QDateTime now = QDateTime::currentDateTime();

	for( auto it = m_sessions.begin(); it != m_sessions.end(); )
	{
		if( it.value().expiry < now )
		{
			it = m_sessions.erase( it );
		}
		else
		{
			++it;
		}
	}

	Session session;
	session.destination = destination;
	session.expiry = now.addSecs( 600 );
	m_sessions.insert( token, session );
}

bool FileReceiver::takeSession( const QString& token, QString& destination )
{
	const auto it = m_sessions.find( token );
	if( it == m_sessions.end() )
	{
		return false;
	}

	if( it.value().expiry < QDateTime::currentDateTime() )
	{
		m_sessions.erase( it );
		return false;
	}

	destination = it.value().destination;
	m_sessions.erase( it );
	return true;
}

void FileReceiver::onNewConnection()
{
	while( m_server != nullptr && m_server->hasPendingConnections() )
	{
		QTcpSocket* socket = m_server->nextPendingConnection();
		if( socket != nullptr )
		{
			new ReceiverConnection( socket, this );
		}
	}
}
