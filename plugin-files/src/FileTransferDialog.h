#pragma once

#include <QDialog>
#include <QList>
#include <QThreadPool>
#include <atomic>
#include <memory>

#include "ComputerControlInterface.h"
#include "Feature.h"

class QComboBox;
class QLabel;
class QLineEdit;
class QListWidget;
class QProgressBar;
class QPushButton;
class QTableWidget;
class QTextEdit;
class QCloseEvent;

struct FileTransferSource
{
	QString fullPath;
	QString relativePath;
	qint64 size{0};
};

struct FileTransferUpdate
{
	QString host;
	QString status;
	qint64 done{0};
	qint64 total{0};
	double bytesPerSecond{0};
	QString error;
	bool final{false};
};

class FileTransferDialog : public QDialog
{
public:
	FileTransferDialog( QWidget* parent,
						const ComputerControlInterfaceList& targets,
						Feature::Uid featureUid );
	~FileTransferDialog() override;

protected:
	void closeEvent( QCloseEvent* event ) override;

private:
	struct TargetRow
	{
		QString host;
		QString token;
		int row{0};
		qint64 done{0};
		qint64 total{0};
	};

	void buildUi();

	void addFiles();
	void addFolder();
	void clearSources();
	void refreshSources();
	void addSource( const QString& fullPath, const QString& relativePath );

	void startTransfer();
	void cancelTransfer();
	void updateRow( const FileTransferUpdate& update );
	void updateOverall();
	void log( const QString& message );

	QString destination() const;

	ComputerControlInterfaceList m_targets;
	Feature::Uid m_featureUid;
	QList<FileTransferSource> m_sources;
	QList<TargetRow> m_rows;
	QThreadPool m_pool;
	std::shared_ptr<std::atomic<bool>> m_cancelled = std::make_shared<std::atomic<bool>>(false);
	bool m_running{false};
	int m_pending{0};

	QLabel* m_targetsLabel{nullptr};
	QComboBox* m_destinationBox{nullptr};
	QListWidget* m_sourcesList{nullptr};
	QTableWidget* m_table{nullptr};
	QProgressBar* m_progress{nullptr};
	QTextEdit* m_log{nullptr};
	QPushButton* m_addFilesButton{nullptr};
	QPushButton* m_addFolderButton{nullptr};
	QPushButton* m_clearButton{nullptr};
	QPushButton* m_transferButton{nullptr};
	QPushButton* m_cancelButton{nullptr};
};
