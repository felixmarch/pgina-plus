# pGina Plus

**Open source Windows authentication, version 1.1.0**

pGina Plus is a pluggable open source Credential Provider replacement for
Windows (Windows 7 and later; Windows 10/11 recommended). Plugins are written in managed code and allow for user
authentication, authorization, session management and logon-time actions: log on
to Windows with accounts from LDAP / Active Directory, MySQL, RADIUS, Kerberos, SSH,
HTTP or mail servers, with local accounts created automatically.

pGina Plus combines the original [pGina](https://github.com/pgina/pgina) 3.2.4.1
with the features of the [pGina fork](https://github.com/MutonUfoAI/pgina), and
keeps the stability and compatibility of the original: it is a drop-in
replacement for pGina 3.x (same settings, same plugin API), and all new features
are opt-in.

## Download

**[Download the latest release](https://github.com/felixmarch/pgina-plus/releases/latest)**
(installer `pGinaPlus-<version>-setup.exe` with its SHA-256 checksum). Older
versions: [all releases](https://github.com/felixmarch/pgina-plus/releases).

[![Build](https://github.com/felixmarch/pgina-plus/actions/workflows/build.yml/badge.svg)](https://github.com/felixmarch/pgina-plus/actions/workflows/build.yml)
The installers are built by GitHub Actions; see [Building on GitHub](doc/development/README.md#building-on-github).

## Documentation

**[Read the documentation](doc/README.md)**, browsable right here on GitHub:

* [Download](doc/download.md) and [Installation](doc/install.md)
* [Documentation](doc/documentation.md): architecture, logon process, configuration
* [Security and maintenance](doc/core/security-maintenance.md): the optional
  features of 1.1.0, including [offline logon](doc/core/offline-logon.md) and
  [configuration export and import](doc/core/config-transfer.md)
* [Plugins](doc/plugins/README.md)
* [FAQ](doc/faq.md)
* [Development](doc/development/README.md): building, writing plugins
* [Support](doc/support.md)

Release notes: [CHANGELOG](CHANGELOG.md) · Merge details: [FORK-MERGE.md](FORK-MERGE.md)

## License

BSD 3-clause, see [LICENSE](LICENSE). pGina Plus is based on the work of the pGina
Team and the contributors of the pGina fork; see [Thanks](doc/thanks.md).
