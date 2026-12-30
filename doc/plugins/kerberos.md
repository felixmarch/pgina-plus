[Home](../README.md) · [Download](../download.md) · [Documentation](../documentation.md) · [Plugins](README.md) · [FAQ](../faq.md) · [Development](../development/README.md) · [Support](../support.md) · [Thanks](../thanks.md)

---

# Kerberos plugin *(new)*

GUID `16E22B15-4116-4FA4-9BB2-57D54BF61A43` · Stage: authentication ·
Author: Seth Walsh (from the pGina fork)

Authenticates the user against a Kerberos realm (MIT Kerberos, Heimdal or Active
Directory) with the Windows Kerberos package (SSPI). It acquires credentials for
the user and asks for a ticket for `krbtgt/<REALM>`.

| Setting | Meaning |
|---|---|
| Realm (`Realm`) | The Kerberos realm, for example `EXAMPLE.COM`. The plugin fails if it is empty |

The realm's KDC must be reachable and known to Windows: through DNS SRV records,
or configured with `ksetup /addkdc EXAMPLE.COM kdc.example.com` on machines that
are not in a domain.

| Message | Meaning |
|---|---|
| Failed to contact authenticating kerberos authority | KDC not reachable |
| Failed due to bad password and/or user name | Wrong credentials |
| Failed due to bad kerberos Security Principal Name | Wrong realm |

The plugin needs its native helper `authdll.dll` (32 bit) / `authdllx64.dll` (64 bit)
next to `pGina.Plugin.Kerberos.dll`; both are installed with the contributed plugins.

*Fixed in pGina Plus:* the strings were passed to the native helper in the wrong
character set, an empty password crashed the pGina service, and SSPI handles leaked.

*New in 1.1.0:* when the KDC can't be contacted, the optional
[offline logon](../core/offline-logon.md) can be used.
