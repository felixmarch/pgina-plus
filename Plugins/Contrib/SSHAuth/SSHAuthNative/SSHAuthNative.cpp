// SSHAuthNative: SSH authentication for the pGina SSHAuth plugin.
//
// Built against a static libssh2 with the WinCNG backend (Windows cryptography),
// see build-libssh2.ps1.  Exported functions, called by pGina.Plugin.SSHAuth:
//
//   int ssh_connect_and_pw_auth(host, port, user, password, errmsg, errlen)
//     1.0.3 entry point: password authentication, ANSI credentials, no host-key
//     check. Kept so existing callers stay unchanged.
//
//   int ssh_connect_and_auth(host, port, user, user_len, password, password_len,
//                            flags, fingerprint, known_hosts, errmsg, errlen)
//     Opt-in host-key check, keyboard-interactive, disable password, and
//     explicit credential lengths (UTF-8 or ANSI bytes from the plugin).
//     Flag 8 sends the password only once over keyboard-interactive.
//
//   int ssh_get_hostkey_fingerprint(host, port, fingerprint, fplen, errmsg, errlen)
//     SHA256 fingerprint of the server host key, for the configuration dialog.
//
// Returns 0 if the SSH server accepted the user.  Otherwise errmsg contains a
// description and the result is
//   1 WSAStartup failed, 2 host name resolution failed, 3/4 no TCP connection,
//   5 libssh2_init failed, 6 no SSH session, 7 SSH handshake failed,
//   8 host key verification failed, 9 no authentication method enabled,
//   10 keyboard-interactive asked for more than a password,
//   or the (negative) libssh2 error code of the failed authentication.
// A failed key exchange is retried (up to 3 connections).
#include <WinSock2.h>
#include <WS2tcpip.h>
#include <wincrypt.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <Windows.h>
// libssh2 is linked statically: without this, libssh2.h declares its functions
// as DLL imports because this project is a DLL (_WINDLL).
#define LIBSSH2_API
#include "libssh2.h"

static const long SSH_TIMEOUT_MS = 30 * 1000;

#define SSHAUTH_FLAG_VERIFY_HOSTKEY         1
#define SSHAUTH_FLAG_KEYBOARD_INTERACTIVE   2
#define SSHAUTH_FLAG_DISABLE_PASSWORD       4
#define SSHAUTH_FLAG_KBD_PASSWORD_ONCE      8

struct sshauth_options {
	const char *host;
	const char *port;
	const char *user;
	int user_len;
	const char *password;
	int password_len;
	int flags;
	const char *fingerprint;
	const char *known_hosts;
};

struct kbd_ctx {
	const char *password;
	int password_len;
	int extra_prompts;
	int once;
	int answered;
};

static int cred_len(const char *s, int len)
{
	if (s == NULL)
		return 0;
	if (len >= 0)
		return len;
	return (int)strlen(s);
}

static void set_errmsg(char *errmsg, int errlen, const char *text)
{
	if (errmsg != NULL && errlen > 0)
		_snprintf_s(errmsg, errlen, _TRUNCATE, "%s", text ? text : "");
}

static void strip_padding(char *s)
{
	size_t n;
	if (s == NULL)
		return;
	n = strlen(s);
	while (n > 0 && (s[n - 1] == '=' || s[n - 1] == '\r' || s[n - 1] == '\n' || s[n - 1] == ' ')) {
		s[n - 1] = '\0';
		n--;
	}
}

static void normalize_fingerprint(const char *in, char *out, int outlen)
{
	const char *p = in;
	if (out == NULL || outlen <= 0)
		return;
	out[0] = '\0';
	if (in == NULL)
		return;
	while (*p == ' ' || *p == '\t')
		p++;
	if (_strnicmp(p, "SHA256:", 7) == 0)
		p += 7;
	_snprintf_s(out, outlen, _TRUNCATE, "%s", p);
	strip_padding(out);
}

static int sha256_fingerprint(LIBSSH2_SESSION *session, char *out, int outlen)
{
	const char *hash;
	DWORD b64len = 0;
	char b64[128];

	if (out == NULL || outlen <= 0)
		return -1;
	out[0] = '\0';
	hash = libssh2_hostkey_hash(session, LIBSSH2_HOSTKEY_HASH_SHA256);
	if (hash == NULL)
		return -1;
	b64len = sizeof(b64);
	if (!CryptBinaryToStringA((const BYTE *)hash, 32, CRYPT_STRING_BASE64 | CRYPT_STRING_NOCRLF, b64, &b64len))
		return -1;
	strip_padding(b64);
	_snprintf_s(out, outlen, _TRUNCATE, "SHA256:%s", b64);
	return 0;
}

static int fingerprints_equal(const char *expected, const char *actual)
{
	char a[128];
	char b[128];
	normalize_fingerprint(expected, a, sizeof(a));
	normalize_fingerprint(actual, b, sizeof(b));
	return a[0] != '\0' && strcmp(a, b) == 0;
}

static int known_hosts_match(LIBSSH2_SESSION *session, const char *host, const char *port, const char *path, char *errmsg, int errlen)
{
	LIBSSH2_KNOWNHOSTS *hosts;
	const char *key;
	size_t keylen = 0;
	int type = 0;
	int added;
	int check;
	int portnum;

	hosts = libssh2_knownhost_init(session);
	if (hosts == NULL) {
		set_errmsg(errmsg, errlen, "Failed to allocate the known-hosts list");
		return 8;
	}
	added = libssh2_knownhost_readfile(hosts, path, LIBSSH2_KNOWNHOST_FILE_OPENSSH);
	if (added < 0) {
		libssh2_knownhost_free(hosts);
		_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed to read known-hosts file %s (%d)", path, added);
		return 8;
	}
	key = libssh2_session_hostkey(session, &keylen, &type);
	if (key == NULL || keylen == 0) {
		libssh2_knownhost_free(hosts);
		set_errmsg(errmsg, errlen, "SSH server did not present a host key");
		return 8;
	}
	portnum = atoi(port);
	if (portnum <= 0)
		portnum = 22;
	check = libssh2_knownhost_checkp(hosts, host, portnum, key, keylen,
		LIBSSH2_KNOWNHOST_TYPE_PLAIN | LIBSSH2_KNOWNHOST_KEYENC_RAW, NULL);
	libssh2_knownhost_free(hosts);
	if (check == LIBSSH2_KNOWNHOST_CHECK_MATCH)
		return 0;
	if (check == LIBSSH2_KNOWNHOST_CHECK_MISMATCH)
		_snprintf_s(errmsg, errlen, _TRUNCATE, "SSH host key of %s does not match %s", host, path);
	else if (check == LIBSSH2_KNOWNHOST_CHECK_NOTFOUND)
		_snprintf_s(errmsg, errlen, _TRUNCATE, "SSH host key of %s is not in %s", host, path);
	else
		_snprintf_s(errmsg, errlen, _TRUNCATE, "SSH host key check against %s failed (%d)", path, check);
	return 8;
}

static int verify_hostkey(LIBSSH2_SESSION *session, const struct sshauth_options *opt, char *errmsg, int errlen)
{
	char actual[128];
	int have_fp;
	int have_file;

	if ((opt->flags & SSHAUTH_FLAG_VERIFY_HOSTKEY) == 0)
		return 0;

	have_fp = opt->fingerprint != NULL && opt->fingerprint[0] != '\0';
	have_file = opt->known_hosts != NULL && opt->known_hosts[0] != '\0';
	if (!have_fp && !have_file) {
		set_errmsg(errmsg, errlen, "Host key verification is enabled, but no fingerprint or known-hosts file is configured");
		return 8;
	}
	if (sha256_fingerprint(session, actual, sizeof(actual)) != 0) {
		set_errmsg(errmsg, errlen, "Failed to read the SSH server host key");
		return 8;
	}
	if (have_fp && !fingerprints_equal(opt->fingerprint, actual)) {
		_snprintf_s(errmsg, errlen, _TRUNCATE, "SSH host key fingerprint mismatch (server %s)", actual);
		return 8;
	}
	if (have_file)
		return known_hosts_match(session, opt->host, opt->port, opt->known_hosts, errmsg, errlen);
	return 0;
}

static void kbd_callback(const char *name, int name_len, const char *instruction,
	int instruction_len, int num_prompts,
	const LIBSSH2_USERAUTH_KBDINT_PROMPT *prompts,
	LIBSSH2_USERAUTH_KBDINT_RESPONSE *responses, void **abstract)
{
	struct kbd_ctx *ctx = (abstract != NULL) ? (struct kbd_ctx *)*abstract : NULL;
	int i;
	(void)name;
	(void)name_len;
	(void)instruction;
	(void)instruction_len;
	(void)prompts;

	/* RFC 4256 allows an initial request with no prompts. */
	if (num_prompts == 0)
		return;

	/* With "once", a later round (e.g. a one-time code) doesn't get the password. */
	if (num_prompts != 1 || ctx == NULL || ctx->password == NULL ||
		(ctx->once && (ctx->answered || ctx->extra_prompts))) {
		if (ctx != NULL)
			ctx->extra_prompts = 1;
		for (i = 0; i < num_prompts; i++) {
			responses[i].text = _strdup("");
			responses[i].length = 0;
		}
		return;
	}

	ctx->answered = 1;
	responses[0].length = (unsigned int)ctx->password_len;
	responses[0].text = (char *)malloc((size_t)ctx->password_len + 1);
	if (responses[0].text == NULL) {
		responses[0].length = 0;
		ctx->extra_prompts = 1;
		return;
	}
	memcpy(responses[0].text, ctx->password, (size_t)ctx->password_len);
	responses[0].text[ctx->password_len] = '\0';
}

static int authenticate(LIBSSH2_SESSION *session, const struct sshauth_options *opt, char *errmsg, int errlen)
{
	int rc = 0;
	int user_len = cred_len(opt->user, opt->user_len);
	int password_len = cred_len(opt->password, opt->password_len);
	int try_password = (opt->flags & SSHAUTH_FLAG_DISABLE_PASSWORD) == 0;
	int try_kbd = (opt->flags & SSHAUTH_FLAG_KEYBOARD_INTERACTIVE) != 0;
	char *ssh_err_desc = NULL;
	struct kbd_ctx kbd;

	if (!try_password && !try_kbd) {
		set_errmsg(errmsg, errlen, "Password authentication is disabled and keyboard-interactive is off");
		return 9;
	}

	if (try_password) {
		rc = libssh2_userauth_password_ex(session, opt->user, (unsigned int)user_len,
			opt->password, (unsigned int)password_len, NULL);
		if (rc == 0)
			return 0;
	}

	if (try_kbd) {
		memset(&kbd, 0, sizeof(kbd));
		kbd.password = opt->password;
		kbd.password_len = password_len;
		kbd.once = (opt->flags & SSHAUTH_FLAG_KBD_PASSWORD_ONCE) != 0;
		*libssh2_session_abstract(session) = &kbd;
		rc = libssh2_userauth_keyboard_interactive_ex(session, opt->user, (unsigned int)user_len, kbd_callback);
		if (rc == 0)
			return 0;
		if (kbd.extra_prompts) {
			set_errmsg(errmsg, errlen, "SSH keyboard-interactive asked for more than the password");
			return 10;
		}
	}

	libssh2_session_last_error(session, &ssh_err_desc, NULL, 0);
	/* opt->user is not necessarily NUL terminated */
	_snprintf_s(errmsg, errlen, _TRUNCATE, "SSH authentication failed for user %.*s (%d: %s)",
		user_len, opt->user, rc, ssh_err_desc ? ssh_err_desc : "");
	return rc;
}

extern "C" {
	static int open_session(const char *host, const char *port, char *errmsg, const int errlen,
		SOCKET *sock_out, LIBSSH2_SESSION **session_out, int *handshake_error, int *libssh2_initialized)
	{
		int rc = 0;
		WSADATA wsa_data;
		ADDRINFOA hints;
		ADDRINFOA *addr_info = NULL;
		SOCKET sock = INVALID_SOCKET;
		int socket_error = 0;
		LIBSSH2_SESSION *ssh_session = NULL;
		char *ssh_err_desc = NULL;

		*sock_out = INVALID_SOCKET;
		*session_out = NULL;
		*handshake_error = 0;
		*libssh2_initialized = 0;

		rc = WSAStartup(MAKEWORD(2, 2), &wsa_data);
		if (rc != 0) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "WSAStartup failed (%d)", rc);
			return 1;
		}

		ZeroMemory(&hints, sizeof(hints));
		hints.ai_family = AF_UNSPEC;
		hints.ai_socktype = SOCK_STREAM;
		hints.ai_protocol = IPPROTO_TCP;
		rc = getaddrinfo(host, port, &hints, &addr_info);
		if (rc != 0 || addr_info == NULL) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Host name resolution failure for %s (%d)", host, rc);
			WSACleanup();
			return 2;
		}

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
		freeaddrinfo(addr_info);
		if (rc == 3) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed to open socket (%d)", socket_error);
			WSACleanup();
			return 3;
		}
		if (rc == 4) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed to open TCP connection to %s port %s (%d)", host, port, socket_error);
			WSACleanup();
			return 4;
		}

		rc = libssh2_init(0);
		if (rc != 0) {
			_snprintf_s(errmsg, errlen, _TRUNCATE, "libssh2 initialization failed (%d)", rc);
			closesocket(sock);
			WSACleanup();
			return 5;
		}
		*libssh2_initialized = 1;

		ssh_session = libssh2_session_init();
		if (ssh_session == NULL) {
			set_errmsg(errmsg, errlen, "Failed to allocate the SSH session");
			libssh2_exit();
			closesocket(sock);
			WSACleanup();
			*libssh2_initialized = 0;
			return 6;
		}
		libssh2_session_set_timeout(ssh_session, SSH_TIMEOUT_MS);

		rc = libssh2_session_handshake(ssh_session, sock);
		if (rc != 0) {
			*handshake_error = rc;
			libssh2_session_last_error(ssh_session, &ssh_err_desc, NULL, 0);
			_snprintf_s(errmsg, errlen, _TRUNCATE, "Failed SSH handshake (%d: %s)", rc, ssh_err_desc ? ssh_err_desc : "");
			libssh2_session_free(ssh_session);
			libssh2_exit();
			closesocket(sock);
			WSACleanup();
			*libssh2_initialized = 0;
			return 7;
		}

		*sock_out = sock;
		*session_out = ssh_session;
		return 0;
	}

	static void close_session(SOCKET sock, LIBSSH2_SESSION *session, int libssh2_initialized)
	{
		if (session != NULL) {
			libssh2_session_disconnect(session, "Finished");
			libssh2_session_free(session);
		}
		if (libssh2_initialized)
			libssh2_exit();
		if (sock != INVALID_SOCKET)
			closesocket(sock);
		WSACleanup();
	}

	static int try_auth(const struct sshauth_options *opt, char *errmsg, const int errlen, int *handshake_error)
	{
		int rc;
		SOCKET sock = INVALID_SOCKET;
		LIBSSH2_SESSION *session = NULL;
		int libssh2_initialized = 0;

		if (errmsg != NULL && errlen > 0)
			errmsg[0] = '\0';
		if (opt == NULL || opt->host == NULL || opt->port == NULL || opt->user == NULL ||
			opt->password == NULL || errmsg == NULL || errlen <= 0)
			return -1;

		rc = open_session(opt->host, opt->port, errmsg, errlen, &sock, &session, handshake_error, &libssh2_initialized);
		if (rc != 0)
			return rc;

		rc = verify_hostkey(session, opt, errmsg, errlen);
		if (rc == 0)
			rc = authenticate(session, opt, errmsg, errlen);

		close_session(sock, session, libssh2_initialized);
		return rc;
	}

	static int retry_auth(const struct sshauth_options *opt, char *errmsg, const int errlen)
	{
		const int attempts = 3;
		int rc = 0;
		int i;
		for (i = 0; i < attempts; i++) {
			int handshake_error = 0;
			rc = try_auth(opt, errmsg, errlen, &handshake_error);
			if (!(rc == 7 && (handshake_error == LIBSSH2_ERROR_KEY_EXCHANGE_FAILURE
					|| handshake_error == LIBSSH2_ERROR_KEX_FAILURE)))
				break;
		}
		return rc;
	}

	__declspec(dllexport) int ssh_connect_and_pw_auth(const char *host, const char *port, const char *user, const char *password, char *errmsg, const int errlen)
	{
		struct sshauth_options opt;
		memset(&opt, 0, sizeof(opt));
		opt.host = host;
		opt.port = port;
		opt.user = user;
		opt.user_len = -1;
		opt.password = password;
		opt.password_len = -1;
		return retry_auth(&opt, errmsg, errlen);
	}

	__declspec(dllexport) int ssh_connect_and_auth(const char *host, const char *port,
		const char *user, int user_len, const char *password, int password_len,
		int flags, const char *fingerprint, const char *known_hosts,
		char *errmsg, const int errlen)
	{
		struct sshauth_options opt;
		memset(&opt, 0, sizeof(opt));
		opt.host = host;
		opt.port = port;
		opt.user = user;
		opt.user_len = user_len;
		opt.password = password;
		opt.password_len = password_len;
		opt.flags = flags;
		opt.fingerprint = fingerprint;
		opt.known_hosts = known_hosts;
		return retry_auth(&opt, errmsg, errlen);
	}

	__declspec(dllexport) int ssh_get_hostkey_fingerprint(const char *host, const char *port,
		char *fingerprint, const int fplen, char *errmsg, const int errlen)
	{
		int rc;
		int handshake_error = 0;
		int libssh2_initialized = 0;
		SOCKET sock = INVALID_SOCKET;
		LIBSSH2_SESSION *session = NULL;

		if (errmsg != NULL && errlen > 0)
			errmsg[0] = '\0';
		if (fingerprint != NULL && fplen > 0)
			fingerprint[0] = '\0';
		if (host == NULL || port == NULL || fingerprint == NULL || fplen <= 0 || errmsg == NULL || errlen <= 0)
			return -1;

		rc = open_session(host, port, errmsg, errlen, &sock, &session, &handshake_error, &libssh2_initialized);
		if (rc != 0)
			return rc;
		if (sha256_fingerprint(session, fingerprint, fplen) != 0) {
			set_errmsg(errmsg, errlen, "Failed to read the SSH server host key");
			rc = 8;
		}
		close_session(sock, session, libssh2_initialized);
		return rc;
	}
}
