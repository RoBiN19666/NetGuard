#include "FileTransferDialog.h"

#include <QApplication>
#include <QPointer>
#include <QAbstractItemView>
#include <QTime>
#include <functional>
#include <QMetaObject>
#include <QCloseEvent>
#include <QComboBox>
#include <QDir>
#include <QDirIterator>
#include <QElapsedTimer>
#include <QFile>
#include <QFileDialog>
#include <QFileInfo>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QLabel>
#include <QListWidget>
#include <QMessageBox>
#include <QProgressBar>
#include <QPushButton>
#include <QRunnable>
#include <QTableWidget>
#include <QTextEdit>
#include <QThread>
#include <QThreadPool>
#include <QTcpSocket>
#include <QUuid>
#include <QVBoxLayout>
#include <QDebug>

#include "FeatureMessage.h"
#include "FileTransferProtocol.h"
#include "NetGuardFilesSettings.h"

namespace
{
QString formatBytes( qint64 bytes )
{
	if( bytes >= 1024LL * 1024 * 1024 )
	{
		return QString::number( bytes / ( 1024.0 * 1024 * 1024 ), 'f', 1 ) + QStringLiteral( " ГБ" );
	}

	if( bytes >= 1024LL * 1024 )
	{
		return QString::number( bytes / ( 1024.0 * 1024 ), 'f', 1 ) + QStringLiteral( " МБ" );
	}

	if( bytes >= 1024 )
	{
		return QString::number( bytes / 1024.0, 'f', 0 ) + QStringLiteral( " КБ" );
	}

	return QString::number( bytes ) + QStringLiteral( " Б" );
}

QString formatSpeed( double bytesPerSecond )
{
	if( bytesPerSecond >= 1024.0 * 1024 )
	{
		return QString::number( bytesPerSecond / ( 1024.0 * 1024 ), 'f', 1 ) + QStringLiteral( " МБ/с" );
	}

	if( bytesPerSecond >= 1024.0 )
	{
		return QString::number( bytesPerSecond / 1024.0, 'f', 0 ) + QStringLiteral( " КБ/с" );
	}

	return QString::number( bytesPerSecond, 'f', 0 ) + QStringLiteral( " Б/с" );
}

QString hostOf( const ComputerControlInterface::Pointer& controlInterface )
{
	if( controlInterface.isNull() )
	{
		return {};
	}

	QString host = controlInterface->computer().hostAddress().toString();
	if( host.isEmpty() )
	{
		host = controlInterface->computerName();
	}

	return host;
}
}

class TransferRunnable : public QRunnable
{
public:
	TransferRunnable( const QString& host,
					  quint16 port,
					  const QString& token,
					  const QList<FileTransferSource>& sources,
					  std::function<void( const FileTransferUpdate& )> callback,
					  std::shared_ptr<std::atomic<bool>> cancelled ) :
		m_host( host ),
		m_port( port ),
		m_token( token ),
		m_sources( sources ),
		m_callback( std::move( callback ) ),
		m_cancelled( cancelled )
	{
		setAutoDelete( true );
	}

	void run() override
	{
		qint64 total = 0;
		for( const auto& source : m_sources )
		{
			total += source.size;
		}

		qint64 done = 0;
		QElapsedTimer timer;
		timer.start();
		qint64 lastReport = 0;

		auto report = [&]( const QString& status, const QString& error, bool final ) {
			FileTransferUpdate update;
			update.host = m_host;
			update.status = status;
			update.done = done;
			update.total = total;
			update.bytesPerSecond = timer.elapsed() > 50 ? done * 1000.0 / timer.elapsed() : 0;
			update.error = error;
			update.final = final;
			m_callback( update );
		};

		auto fail = [&]( const QString& message ) {
			report( QStringLiteral( "Ошибка" ), message, true );
		};

		QTcpSocket socket;
		bool connected = false;

		for( int attempt = 0; attempt < 25 && m_cancelled->load() == false; ++attempt )
		{
			socket.connectToHost( m_host, m_port );
			if( socket.waitForConnected( 300 ) )
			{
				connected = true;
				break;
			}

			socket.abort();
			QThread::msleep( 200 );
		}

		if( connected == false )
		{
			fail( QStringLiteral( "Не удалось подключиться к %1:%2. Проверьте, что на ПК установлен плагин и открыт порт 47010." )
				  .arg( m_host ).arg( m_port ) );
			return;
		}

		if( sendLine( socket, QStringLiteral( "HELLO " ) + m_token ) == false )
		{
			fail( QStringLiteral( "Ошибка отправки HELLO" ) );
			return;
		}

		QString response = readLine( socket, 10000 );
		if( response != QLatin1String( "OK" ) )
		{
			fail( response.startsWith( QLatin1String( "ERR " ) ) ? response.mid( 4 ) : QStringLiteral( "Приёмник отклонил подключение" ) );
			return;
		}

		for( const auto& source : m_sources )
		{
			if( m_cancelled->load() )
			{
				socket.abort();
				report( QStringLiteral( "Отменено" ), QString(), true );
				return;
			}

			QFile file( source.fullPath );
			if( file.open( QIODevice::ReadOnly ) == false )
			{
				fail( QStringLiteral( "Не удалось прочитать файл: " ) + source.fullPath );
				return;
			}

			const QByteArray relative = source.relativePath.toUtf8().toBase64();
			if( sendLine( socket, QStringLiteral( "FILE " ) + QString::fromLatin1( relative ) + QLatin1Char( ' ' ) + QString::number( source.size ) ) == false )
			{
				fail( QStringLiteral( "Ошибка отправки заголовка файла" ) );
				return;
			}

			response = readLine( socket, 10000 );
			if( response != QLatin1String( "OK" ) )
			{
				fail( response.startsWith( QLatin1String( "ERR " ) ) ? response.mid( 4 ) : QStringLiteral( "Приёмник не принял файл" ) );
				return;
			}

			while( file.atEnd() == false )
			{
				if( m_cancelled->load() )
				{
					socket.abort();
					report( QStringLiteral( "Отменено" ), QString(), true );
					return;
				}

				const QByteArray chunk = file.read( 512 * 1024 );
				if( chunk.isEmpty() )
				{
					break;
				}

				if( socket.write( chunk ) != chunk.size() || socket.waitForBytesWritten( 30000 ) == false )
				{
					fail( QStringLiteral( "Ошибка передачи данных" ) );
					return;
				}

				done += chunk.size();

				if( timer.elapsed() - lastReport >= 100 )
				{
					lastReport = timer.elapsed();
					report( QStringLiteral( "Копирование" ), QString(), false );
				}
			}

			response = readLine( socket, 60000 );
			if( response != QLatin1String( "OK" ) )
			{
				fail( response.startsWith( QLatin1String( "ERR " ) ) ? response.mid( 4 ) : QStringLiteral( "Приёмник не подтвердил файл" ) );
				return;
			}

			report( QStringLiteral( "Копирование" ), QString(), false );
		}

		sendLine( socket, QStringLiteral( "DONE" ) );
		readLine( socket, 10000 );
		socket.disconnectFromHost();

		report( QStringLiteral( "Готово" ), QString(), true );
	}

private:
	bool sendLine( QTcpSocket& socket, const QString& line )
	{
		if( socket.state() != QAbstractSocket::ConnectedState )
		{
			return false;
		}

		socket.write( line.toUtf8() + '\n' );
		return socket.waitForBytesWritten( 5000 );
	}

	QString readLine( QTcpSocket& socket, int timeoutMs )
	{
		QElapsedTimer timer;
		timer.start();

		while( timer.elapsed() < timeoutMs )
		{
			if( m_cancelled->load() )
			{
				socket.abort();
				return {};
			}

			if( socket.canReadLine() )
			{
				return QString::fromUtf8( socket.readLine() ).trimmed();
			}

			if( socket.waitForReadyRead( 200 ) == false &&
				socket.state() != QAbstractSocket::ConnectedState )
			{
				return {};
			}
		}

		return {};
	}

	QString m_host;
	quint16 m_port;
	QString m_token;
	QList<FileTransferSource> m_sources;
	std::function<void( const FileTransferUpdate& )> m_callback;
	std::shared_ptr<std::atomic<bool>> m_cancelled;
};

FileTransferDialog::FileTransferDialog( QWidget* parent,
										const ComputerControlInterfaceList& targets,
										Feature::Uid featureUid ) :
	QDialog( parent ),
	m_targets( targets ),
	m_featureUid( featureUid )
{
	m_pool.setMaxThreadCount( NetGuardFilesSettings::maxParallel() );
	buildUi();
}

FileTransferDialog::~FileTransferDialog()
{
	m_cancelled->store( true );
	m_pool.waitForDone( 5000 );
}

void FileTransferDialog::buildUi()
{
	setWindowTitle( tr( "Передача файлов" ) );
	resize( 920, 700 );

	auto* layout = new QVBoxLayout( this );

	auto* top = new QHBoxLayout;
	m_targetsLabel = new QLabel( tr( "Компьютеров: %1" ).arg( m_targets.size() ), this );
	top->addWidget( m_targetsLabel );
	top->addStretch();
	top->addWidget( new QLabel( tr( "Куда на ПК:" ), this ) );

	m_destinationBox = new QComboBox( this );
	m_destinationBox->setEditable( true );

	const QString configuredDestination = NetGuardFilesSettings::defaultDestination();
	m_destinationBox->addItem( configuredDestination );
	if( configuredDestination.compare( QStringLiteral( "C:\\Exchange" ), Qt::CaseInsensitive ) != 0 )
	{
		m_destinationBox->addItem( QStringLiteral( "C:\\Exchange" ) );
	}
	m_destinationBox->addItem( QStringLiteral( "C:\\Users\\Public\\Documents\\Exchange" ) );
	m_destinationBox->addItem( QStringLiteral( "C:\\Temp" ) );
	m_destinationBox->setCurrentText( configuredDestination );
	m_destinationBox->setMinimumWidth( 320 );
	top->addWidget( m_destinationBox );
	layout->addLayout( top );

	auto* buttons = new QHBoxLayout;
	m_addFilesButton = new QPushButton( tr( "Добавить файлы" ), this );
	m_addFolderButton = new QPushButton( tr( "Добавить папку" ), this );
	m_clearButton = new QPushButton( tr( "Очистить" ), this );
	buttons->addWidget( m_addFilesButton );
	buttons->addWidget( m_addFolderButton );
	buttons->addWidget( m_clearButton );
	buttons->addStretch();
	layout->addLayout( buttons );

	m_sourcesList = new QListWidget( this );
	m_sourcesList->setMaximumHeight( 130 );
	layout->addWidget( m_sourcesList );

	m_table = new QTableWidget( 0, 5, this );
	m_table->setHorizontalHeaderLabels( { tr( "Компьютер" ), tr( "Состояние" ), tr( "Прогресс" ), tr( "Скорость" ), tr( "Ошибка" ) } );
	m_table->horizontalHeader()->setSectionResizeMode( 0, QHeaderView::ResizeToContents );
	m_table->horizontalHeader()->setSectionResizeMode( 1, QHeaderView::ResizeToContents );
	m_table->horizontalHeader()->setSectionResizeMode( 2, QHeaderView::ResizeToContents );
	m_table->horizontalHeader()->setSectionResizeMode( 3, QHeaderView::ResizeToContents );
	m_table->horizontalHeader()->setSectionResizeMode( 4, QHeaderView::Stretch );
	m_table->setEditTriggers( QAbstractItemView::NoEditTriggers );
	m_table->setSelectionBehavior( QAbstractItemView::SelectRows );
	m_table->verticalHeader()->setVisible( false );

	for( const auto& target : m_targets )
	{
		const QString host = hostOf( target );
		if( host.isEmpty() )
		{
			continue;
		}

		const int row = m_table->rowCount();
		m_table->insertRow( row );
		m_table->setItem( row, 0, new QTableWidgetItem( host ) );
		m_table->setItem( row, 1, new QTableWidgetItem( tr( "Ожидание" ) ) );
	}

	layout->addWidget( m_table, 1 );

	m_progress = new QProgressBar( this );
	m_progress->setRange( 0, 100 );
	m_progress->setValue( 0 );
	layout->addWidget( m_progress );

	m_log = new QTextEdit( this );
	m_log->setReadOnly( true );
	m_log->setMaximumHeight( 110 );
	layout->addWidget( m_log );

	auto* bottom = new QHBoxLayout;
	bottom->addStretch();
	m_transferButton = new QPushButton( tr( "Передать" ), this );
	m_transferButton->setDefault( true );
	m_cancelButton = new QPushButton( tr( "Отмена" ), this );
	m_cancelButton->setEnabled( false );
	bottom->addWidget( m_transferButton );
	bottom->addWidget( m_cancelButton );
	layout->addLayout( bottom );

	connect( m_addFilesButton, &QPushButton::clicked, this, [this]() { addFiles(); } );
	connect( m_addFolderButton, &QPushButton::clicked, this, [this]() { addFolder(); } );
	connect( m_clearButton, &QPushButton::clicked, this, [this]() { clearSources(); } );
	connect( m_transferButton, &QPushButton::clicked, this, [this]() { startTransfer(); } );
	connect( m_cancelButton, &QPushButton::clicked, this, [this]() { cancelTransfer(); } );
}

void FileTransferDialog::addFiles()
{
	const QStringList files = QFileDialog::getOpenFileNames( this, tr( "Файлы для передачи" ) );
	for( const QString& file : files )
	{
		addSource( file, QFileInfo( file ).fileName() );
	}

	refreshSources();
}

void FileTransferDialog::addFolder()
{
	const QString folder = QFileDialog::getExistingDirectory( this, tr( "Папка для передачи" ) );
	if( folder.isEmpty() )
	{
		return;
	}

	const QString root = QDir( folder ).absolutePath();
	const QString rootName = QFileInfo( root ).fileName();

	QDirIterator iterator( root, QDir::Files, QDirIterator::Subdirectories );
	while( iterator.hasNext() )
	{
		const QString file = iterator.next();
		QString relative = QDir( root ).relativeFilePath( file );
		relative.replace( QLatin1Char( '\\' ), QLatin1Char( '/' ) );
		relative = rootName + QLatin1Char( '/' ) + relative;
		addSource( file, relative );
	}

	refreshSources();
}

void FileTransferDialog::addSource( const QString& fullPath, const QString& relativePath )
{
	for( const auto& existing : m_sources )
	{
		if( existing.fullPath.compare( fullPath, Qt::CaseInsensitive ) == 0 )
		{
			return;
		}
	}

	FileTransferSource source;
	source.fullPath = fullPath;
	source.relativePath = relativePath;
	source.size = QFileInfo( fullPath ).size();
	m_sources.append( source );
}

void FileTransferDialog::clearSources()
{
	if( m_running )
	{
		return;
	}

	m_sources.clear();
	refreshSources();
}

void FileTransferDialog::refreshSources()
{
	m_sourcesList->clear();
	qint64 total = 0;

	for( const auto& source : m_sources )
	{
		m_sourcesList->addItem( source.relativePath + QStringLiteral( "   (" ) + formatBytes( source.size ) + QLatin1Char( ')' ) );
		total += source.size;
	}

	m_targetsLabel->setText( tr( "Компьютеров: %1, файлов: %2 (%3)" )
							 .arg( m_targets.size() )
							 .arg( m_sources.size() )
							 .arg( formatBytes( total ) ) );
}

void FileTransferDialog::startTransfer()
{
	if( m_running )
	{
		return;
	}

	if( m_sources.isEmpty() )
	{
		QMessageBox::warning( this, tr( "Передача файлов" ), tr( "Добавьте файлы или папку." ) );
		return;
	}

	const QString destination = m_destinationBox->currentText().trimmed();
	if( destination.isEmpty() )
	{
		QMessageBox::warning( this, tr( "Передача файлов" ), tr( "Укажите папку назначения." ) );
		return;
	}

	if( QDir::isAbsolutePath( destination ) == false )
	{
		QMessageBox::warning( this, tr( "Передача файлов" ), tr( "Папка назначения должна быть абсолютным путём, например C:\\Exchange." ) );
		return;
	}

	m_rows.clear();
	m_table->setRowCount( 0 );
	m_log->clear();
	m_progress->setValue( 0 );
	m_cancelled->store( false );
	m_running = true;
	m_pending = 0;

	m_transferButton->setEnabled( false );
	m_cancelButton->setEnabled( true );
	m_addFilesButton->setEnabled( false );
	m_addFolderButton->setEnabled( false );
	m_clearButton->setEnabled( false );

	qint64 totalBytes = 0;
	for( const auto& source : m_sources )
	{
		totalBytes += source.size;
	}

	for( const auto& target : m_targets )
	{
		const QString host = hostOf( target );
		if( host.isEmpty() )
		{
			continue;
		}

		const QString token = QUuid::createUuid().toString( QUuid::WithoutBraces );

		FeatureMessage message( m_featureUid, FileTransferProtocol::Prepare );
		message.addArgument( FileTransferProtocol::Token, token );
		message.addArgument( FileTransferProtocol::Destination, destination );
		target->sendFeatureMessage( message );

		TargetRow row;
		row.host = host;
		row.token = token;
		row.row = m_table->rowCount();
		row.total = totalBytes;

		m_table->insertRow( row.row );
		m_table->setItem( row.row, 0, new QTableWidgetItem( host ) );
		m_table->setItem( row.row, 1, new QTableWidgetItem( tr( "Ожидание" ) ) );
		m_table->setItem( row.row, 2, new QTableWidgetItem( QStringLiteral( "0%" ) ) );
		m_table->setItem( row.row, 3, new QTableWidgetItem( QString() ) );
		m_table->setItem( row.row, 4, new QTableWidgetItem( QString() ) );

		m_rows.append( row );
		m_pending++;
	}

	if( m_rows.isEmpty() )
	{
		QMessageBox::warning( this, tr( "Передача файлов" ), tr( "Не выбрано ни одного компьютера." ) );
		m_running = false;
		m_transferButton->setEnabled( true );
		m_cancelButton->setEnabled( false );
		m_addFilesButton->setEnabled( true );
		m_addFolderButton->setEnabled( true );
		m_clearButton->setEnabled( true );
		return;
	}

	log( tr( "Старт: %1 ПК, %2 файлов" ).arg( m_rows.size() ).arg( m_sources.size() ) );

	QPointer<FileTransferDialog> self( this );

	for( const auto& row : m_rows )
	{
		FileTransferUpdate initial;
		initial.host = row.host;
		initial.status = tr( "Подключение" );
		initial.total = row.total;
		updateRow( initial );

		auto* runnable = new TransferRunnable(
			row.host,
			FileTransferProtocol::Port,
			row.token,
			m_sources,
			[self]( const FileTransferUpdate& update ) {
				if( self.isNull() )
				{
					return;
				}

				QMetaObject::invokeMethod( self, [self, update]() { if( self ) { self->updateRow( update ); } }, Qt::QueuedConnection );
			},
			m_cancelled );

		m_pool.start( runnable );
	}
}

void FileTransferDialog::cancelTransfer()
{
	if( m_running == false )
	{
		return;
	}

	m_cancelled->store( true );
	m_cancelButton->setEnabled( false );
	log( tr( "Отмена..." ) );
}

void FileTransferDialog::updateRow( const FileTransferUpdate& update )
{
	for( auto& row : m_rows )
	{
		if( row.host != update.host )
		{
			continue;
		}

		row.done = update.done;
		row.total = update.total;

		if( m_table->item( row.row, 1 ) != nullptr )
		{
			m_table->item( row.row, 1 )->setText( update.status );
		}

		const QString percent = update.total > 0
			? QString::number( update.done * 100 / update.total ) + QLatin1Char( '%' )
			: QString();
		if( m_table->item( row.row, 2 ) != nullptr )
		{
			m_table->item( row.row, 2 )->setText( percent );
		}

		if( m_table->item( row.row, 3 ) != nullptr )
		{
			m_table->item( row.row, 3 )->setText( update.bytesPerSecond > 0 ? formatSpeed( update.bytesPerSecond ) : QString() );
		}

		if( m_table->item( row.row, 4 ) != nullptr )
		{
			m_table->item( row.row, 4 )->setText( update.error );
		}

		if( update.final )
		{
			m_pending--;
			log( row.host + QStringLiteral( ": " ) + update.status +
				 ( update.error.isEmpty() ? QString() : QStringLiteral( " — " ) + update.error ) );
		}

		break;
	}

	updateOverall();

	if( m_pending <= 0 && m_running )
	{
		m_running = false;
		m_transferButton->setEnabled( true );
		m_cancelButton->setEnabled( false );
		m_addFilesButton->setEnabled( true );
		m_addFolderButton->setEnabled( true );
		m_clearButton->setEnabled( true );
		log( tr( "Передача завершена." ) );
	}
}

void FileTransferDialog::updateOverall()
{
	qint64 done = 0;
	qint64 total = 0;

	for( const auto& row : m_rows )
	{
		done += row.done;
		total += row.total;
	}

	m_progress->setValue( total > 0 ? static_cast<int>( done * 100 / total ) : 0 );
}

void FileTransferDialog::log( const QString& message )
{
	m_log->append( QTime::currentTime().toString( QStringLiteral( "HH:mm:ss" ) ) + QStringLiteral( "  " ) + message );
}

void FileTransferDialog::closeEvent( QCloseEvent* event )
{
	if( m_running )
	{
		m_cancelled->store( true );
		m_pool.waitForDone( 3000 );
	}

	QDialog::closeEvent( event );
}
