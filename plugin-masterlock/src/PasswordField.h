#pragma once

#include <QIcon>
#include <QWidget>

class QLineEdit;
class QToolButton;

class PasswordField : public QWidget
{
	Q_OBJECT

public:
	explicit PasswordField( QWidget* parent = nullptr );

	QLineEdit* lineEdit() const;
	QString text() const;
	void clear();
	void setPlaceholderText( const QString& text );

private:
	void setPasswordVisible( bool visible );
	QIcon eyeIcon( bool visible ) const;

	QLineEdit* m_edit{nullptr};
	QToolButton* m_toggle{nullptr};
};
