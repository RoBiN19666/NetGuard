#include "PasswordField.h"

#include <QHBoxLayout>
#include <QIcon>
#include <QLineEdit>
#include <QPainter>
#include <QPainterPath>
#include <QSize>
#include <QPixmap>
#include <QToolButton>

PasswordField::PasswordField( QWidget* parent ) :
	QWidget( parent )
{
	auto* layout = new QHBoxLayout( this );
	layout->setContentsMargins( 0, 0, 0, 0 );
	layout->setSpacing( 0 );

	m_edit = new QLineEdit( this );
	m_edit->setEchoMode( QLineEdit::Password );
	m_edit->setMinimumWidth( 240 );

	m_toggle = new QToolButton( this );
	m_toggle->setCheckable( true );
	m_toggle->setAutoRaise( true );
	m_toggle->setCursor( Qt::PointingHandCursor );
	m_toggle->setIconSize( QSize( 18, 18 ) );
	m_toggle->setFixedWidth( 30 );
	m_toggle->setToolTip( tr( "Показать пароль" ) );
	m_toggle->setIcon( eyeIcon( false ) );

	layout->addWidget( m_edit, 1 );
	layout->addWidget( m_toggle );

	setFocusProxy( m_edit );

	connect( m_toggle, &QToolButton::toggled, this, [this]( bool checked ) {
		setPasswordVisible( checked );
	} );
}

QLineEdit* PasswordField::lineEdit() const
{
	return m_edit;
}

QString PasswordField::text() const
{
	return m_edit->text();
}

void PasswordField::clear()
{
	m_edit->clear();
	m_toggle->setChecked( false );
	setPasswordVisible( false );
}

void PasswordField::setPlaceholderText( const QString& text )
{
	m_edit->setPlaceholderText( text );
}

void PasswordField::setPasswordVisible( bool visible )
{
	m_edit->setEchoMode( visible ? QLineEdit::Normal : QLineEdit::Password );
	m_toggle->setIcon( eyeIcon( visible ) );
	m_toggle->setToolTip( visible ? tr( "Скрыть пароль" ) : tr( "Показать пароль" ) );
}

QIcon PasswordField::eyeIcon( bool visible ) const
{
	QPixmap pixmap( 32, 32 );
	pixmap.fill( Qt::transparent );

	QPainter painter( &pixmap );
	painter.setRenderHint( QPainter::Antialiasing );

	QPen pen( palette().color( QPalette::WindowText ), 2.2 );
	pen.setCapStyle( Qt::RoundCap );
	pen.setJoinStyle( Qt::RoundJoin );
	painter.setPen( pen );
	painter.setBrush( Qt::NoBrush );

	QPainterPath eye;
	eye.moveTo( 3, 16 );
	eye.quadTo( 16, 3, 29, 16 );
	eye.quadTo( 16, 29, 3, 16 );
	painter.drawPath( eye );
	painter.drawEllipse( QPointF( 16, 16 ), 4.5, 4.5 );

	if( visible == false )
	{
		painter.drawLine( QPointF( 6, 27 ), QPointF( 26, 5 ) );
	}

	painter.end();
	return QIcon( pixmap );
}
