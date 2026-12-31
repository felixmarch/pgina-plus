[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# MySQL plugin

GUID `A89DF410-53CA-4FE1-A6CA-4479B841CA19` · Stages: authentication,
authorization, gateway

Uses a MySQL database as the account database.

## Server

Host, port (3306), SSL, user, password (stored encrypted), database.

## User table

Table `users` with configurable columns: user name (`user_name`), hash method
(`hash_method`), password hash (`password`), primary key (`user_id`).

Supported hash methods (value of the hash method column, upper case): `NONE`, `MD5`, `SMD5`,
`SHA1`, `SSHA1`, `SHA256`, `SSHA256`, `SHA384`, `SSHA384`, `SHA512`, `SSHA512`.
Salted hashes have the salt appended to the hash. Hash encoding: hex or Base64.

Example:

```sql
CREATE TABLE users (
  user_id INT AUTO_INCREMENT PRIMARY KEY,
  user_name VARCHAR(128) NOT NULL UNIQUE,
  hash_method VARCHAR(16) NOT NULL,
  password TEXT NOT NULL
);
INSERT INTO users (user_name, hash_method, password)
  VALUES ('jdoe', 'SHA1', SHA1('secret'));   -- hex encoding
```

## Groups

Tables `groups` (`group_id`, `group_name`) and `usergroup` (`user_id`, `group_id`);
all names are configurable. `groups` is a reserved word in MySQL 8.0.2 and later.
The [current connector](#current-mysql-connector) quotes table names, so the
default works with it. With the classic connector, use another table name there
(`GroupTableName`).

* **Authorization:** ordered rules *member of / not member of / always → allow /
  deny*, optionally only for users authenticated by MySQL (`AuthzRequireMySqlAuth`).
* **Gateway:** rules *member of / not member of / always → add to local group*.
* **Prevent logon on server error** (`PreventLogonOnServerError`): what the gateway
  does if MySQL can't be reached.

## Optional features *(new in 1.1.0)*

The **Optional features...** button at the bottom of the plugin settings opens
these options. All are off by default.

| Option | Setting |
|---|---|
| Use the current MySQL connector (MySQL 8 and later, MariaDB) | `UseModernConnector` |
| Require TLS and verify the server certificate | `VerifyServerCertificate` |
| Don't check whether the certificate was revoked | `SkipRevocationCheck` |
| Allow retrieval of the server's public key without TLS | `AllowPublicKeyRetrieval` |
| Accept bcrypt and PBKDF2 password hashes | `AcceptModernHashes` |

### Current MySQL connector

By default the plugin uses MySQL Connector/NET 6.4.3 from 2011, which can't log
on to MySQL 8 and later with their default settings. This option switches to
[MySqlConnector](https://mysqlconnector.net/) 2.6.2, which supports MySQL 8 and
later, MariaDB, the `caching_sha2_password` login method and TLS 1.2.

* Needs **.NET Framework 4.6.2** or later (included in Windows 10 and later).
* The libraries are installed with the core plugins to `lib\mysql` in the
  installation folder and are only loaded when needed. If they can't be loaded,
  the connection fails; the plugin doesn't fall back to the classic connector.
* The test button in the plugin settings uses the selected connector before you
  save.
* Plain table names such as `groups` or `db.groups` are quoted with backticks, so
  reserved words work. Names that are already quoted and column names are used
  as entered.
* If a connection fails, the log and the test button show the reason, for
  example why a certificate was rejected.

Encryption with the current connector:

| Setting | Connection |
|---|---|
| SSL off | TLS if the server offers it, without checking the certificate |
| SSL on | TLS required, without checking the certificate |
| **Require TLS and verify the server certificate** | TLS required. The certificate must be trusted by Windows, match the configured host name and pass the revocation check |

The certificate that MySQL generates for itself is self-signed, so verification
needs a certificate from a CA that Windows trusts. For the revocation check, the
certificate needs a CRL distribution point or an OCSP address that this computer
can reach. Certificates of private CAs often have neither and are rejected.

**Don't check whether the certificate was revoked** turns off only the revocation
check, for such private CAs. The certificate must still be trusted and match the
host name, but a revoked certificate is accepted until it expires or its CA is
removed. The option has no effect unless certificate verification is on.

**Allow retrieval of the server's public key without TLS** is only needed for
`caching_sha2_password` accounts on servers that offer no TLS. An attacker on the
network path could intercept the password this way, so prefer TLS. The option
can't be changed in the dialog while certificate verification is on, because
that always uses TLS.

### bcrypt and PBKDF2 hashes

**Accept bcrypt and PBKDF2 password hashes** adds two values for the hash method
column. They work with either connector, and existing users with other hash
methods keep working. Both formats contain their own salt and parameters, so the
hash encoding setting doesn't apply. The password is encoded as UTF-8.

**`BCRYPT`**: hashes starting with `$2a$`, `$2b$` or `$2y$`, with a cost from 4 to
18, as produced by PHP `password_hash()`, `htpasswd -B` and common bcrypt
libraries. Needs .NET Framework 4.6.2 or later and the libraries in `lib\mysql`.
bcrypt only considers the first 72 bytes of a password.

**`PBKDF2`**: one of these formats, each with SHA-1, SHA-256 or SHA-512:

| Format | Example layout |
|---|---|
| Django | `pbkdf2_sha256$<iterations>$<salt>$<base64 hash>`, also `pbkdf2_sha1`, `pbkdf2_sha512` |
| passlib | `$pbkdf2-sha256$<iterations>$<salt>$<hash>`, also `$pbkdf2-sha512$` and `$pbkdf2$` (SHA-1) |
| OpenLDAP | `{PBKDF2-SHA256}<iterations>$<salt>$<hash>`, also `{PBKDF2-SHA1}` and `{PBKDF2-SHA512}` |

Up to 10,000,000 iterations are accepted, and the derived hash must be 16 to 128
bytes long. PBKDF2 has no additional requirements.

Example for the password `secret`:

```sql
INSERT INTO users (user_name, hash_method, password)
  VALUES ('asmith', 'PBKDF2',
          'pbkdf2_sha256$600000$examplesalt1$Ktw3yVKjtBnLeAZWKI5C0x3kBp+jWXej+jtlVbODYrw=');
```

The password column must hold the complete string (60 characters for bcrypt,
often more than 80 for PBKDF2). A malformed hash fails the logon, and the reason
is written to the log.

## Offline logon

The plugin supports [offline logon](../core/offline-logon.md), including the
cached authorization decision and groups.
