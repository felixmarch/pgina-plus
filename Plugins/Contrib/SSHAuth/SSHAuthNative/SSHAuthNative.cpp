// SSHAuthNative: SSH password authentication for the pGina SSHAuth plugin.
//
// Built against a static libssh2 with the WinCNG backend (Windows cryptography),
// see build-libssh2.ps1.  Exported function, called by pGina.Plugin.SSHAuth:
//
//   int ssh_connect_and_pw_auth(host, port, user, password, errmsg, errlen)
//
// Returns 0 if the SSH server accepted the user name and password.  Otherwise
// errmsg contains a description and the result is
//   1 WSAStartup failed, 2 host name resolution failed, 3/4 no TCP connection,
//   5 libssh2_init failed, 6 no SSH session, 7 SSH handshake failed,
//   or the (negative) libssh2 error code of the failed authentication.
// A failed key exchange is retried (up to 3 connections).
#include <WinSock2.h>
#include <WS2tcpip.h>
#include <stdio.h>
#include <Windows.h>
// libssh2 is linked statically: without this, libssh2.h declares its functions
// as DLL imports because this project is a DLL (_WINDLL).
#define LIBSSH2_API
#include "libssh2.h"

// Seconds to wait for the SSH server in each step, so that an unresponsive
// server can't block the logon.
static const long SSH_TIMEOUT_MS = 30 * 1000;

extern "C" {
	// One connection attempt; *handshake_error is the libssh2 error of a failed handshake.
	static int try_auth(const char *host, const char *port, const char *user, const char *password, char *errmsg, const int errlen, int *handshake_error)
	{
		int rc = 0;
		WSADATA wsa_data;
		ADDRINFOA hints;
		ADDRINFOA *addr_info = NULL;
		SOCKET sock = INVALID_SOCKET;
		int socket_error = 0;
		LIBSSH2_SESSION *ssh_session = NULL;
		bool libssh2_initialized = false;
		char *ssh_err_desc = NULL;

		if (errmsg != NULL && errlen > 0)
			errmsg[0] = '\0';
		if (host == NULL || port == NULL || user == NULL || password == NULL || errmsg == NULL || errlen <= 0)
			return -1;

		rc = WSAStartup(MAKEWORD(2, 2), &wsa_data);
		if (rc != 0) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "WSAStartup failed (%d)", rc);
			return 1;
		}

		ZeroMemory(&hints, sizeof(hints));
		hints.ai_family = AF_UNSPEC;      // IPv4 and IPv6
		hints.ai_socktype = SOCK_STREAM;
		hints.ai_protocol = IPPROTO_TCP;
		rc = getaddrinfo(host, port, &hints, &addr_info);
		if (rc != 0 || addr_info == NULL) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Host name resolution failure for %s (%d)", host, rc);
			rc = 2;
			goto cleanup;
		}

		// Try every address of the host until a TCP connection succeeds
		rc = 3;
		for (ADDRINFOA *ai = addr_info; ai != NULL; ai = ai->ai_next) {
			sock = socket(ai->ai_family, ai->ai_socktype, ai->ai_protocol);
			if (sock == INVALID_SOCKET) {
				socket_error = WSAGetLastError();
				continue;
			}
			if (connect(sock, ai->ai_addr, (int)ai->ai_addrlen) == 0) {
				rc = 0;
				break;
			}
			socket_error = WSAGetLastError();
			rc = 4;
			closesocket(sock);
			sock = INVALID_SOCKET;
		}
		if (rc == 3) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed to open socket (%d)", socket_error);
			goto cleanup;
		}
		if (rc == 4) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed to open TCP connection to %s port %s (%d)", host, port, socket_error);
			goto cleanup;
		}

		rc = libssh2_init(0);
		if (rc != 0) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "libssh2 initialization failed (%d)", rc);
			rc = 5;
			goto cleanup;
		}
		libssh2_initialized = true;

		ssh_session = libssh2_session_init();
		if (ssh_session == NULL) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed to allocate the SSH session");
			rc = 6;
			goto cleanup;
		}
		libssh2_session_set_timeout(ssh_session, SSH_TIMEOUT_MS);

		rc = libssh2_session_handshake(ssh_session, sock);
		if (rc != 0) {
			*handshake_error = rc;
			libssh2_session_last_error(ssh_session, &ssh_err_desc, NULL, 0);
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed SSH handshake (%d: %s)", rc, ssh_err_desc ? ssh_err_desc : "");
			rc = 7;
			goto cleanup;
		}

		// rc == 0 if and only if the authentication succeeded
		rc = libssh2_userauth_password(ssh_session, user, password);
		if (rc != 0) {
			// error details (likely an incorrect password)
			libssh2_session_last_error(ssh_session, &ssh_err_desc, NULL, 0);
			_snprintf_s(errmsg, errlen, _TRUNCATE, "SSH authentication failed for user %s (%d: %s)", user, rc, ssh_err_desc ? ssh_err_desc : "");
		}
		libssh2_session_disconnect(ssh_session, "Finished");

	cleanup:
		if (ssh_session != NULL)
			libssh2_session_free(ssh_session);
		if (libssh2_initialized)
			libssh2_exit();
		if (sock != INVALID_SOCKET)
			closesocket(sock);
		if (addr_info != NULL)
			freeaddrinfo(addr_info);
		WSACleanup();
		return rc;
	}

	__declspec(dllexport) int ssh_connect_and_pw_auth(const char *host, const char *port, const char *user, const char *password, char *errmsg, const int errlen)
	{
		// The key exchange occasionally fails at random (seen with OpenSSH 9.5 and
		// the WinCNG backend). It happens before the password is sent, so a new
		// connection is safe; retry it a few times instead of failing the logon.
		// libssh2 reports a failed exchange_keys() as KEY_EXCHANGE_FAILURE (-8);
		// KEX_FAILURE (-5) is the earlier method-negotiation error.
		const int attempts = 3;
		int rc = 0;
		for (int i = 0; i < attempts; i++) {
			int handshake_error = 0;
			rc = try_auth(host, port, user, password, errmsg, errlen, &handshake_error);
			if (!(rc == 7 && (handshake_error == LIBSSH2_ERROR_KEY_EXCHANGE_FAILURE
					|| handshake_error == LIBSSH2_ERROR_KEX_FAILURE)))
				break;
		}
		return rc;
	}
};
