#pragma once

#include <QtGlobal>

namespace FileTransferProtocol
{
	constexpr quint16 Port = 47010;

	enum Command
	{
		Prepare = 1
	};

	enum Argument
	{
		Token = 0,
		Destination = 1
	};
}
