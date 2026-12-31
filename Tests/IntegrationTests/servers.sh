#!/bin/bash
# Disposable servers for the integration tests (ServerTests.cs).
# Runs as root in an Ubuntu 24.04 WSL distribution on a disposable computer.
#
#   servers.sh setup <password> <output dir> <server>...
#   servers.sh sql <statement>
#   servers.sh stop|start <server>
#   servers.sh show <what>
#   servers.sh logs <output dir>
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive LC_ALL=C.UTF-8
BASE=/srv/pgina
LOGS=$BASE/logs
mkdir -p "$BASE" "$LOGS"
chmod 755 "$BASE"

say() { echo "$*" >&2; }

apt_install() {
    printf '#!/bin/sh\nexit 101\n' > /usr/sbin/policy-rc.d
    chmod 755 /usr/sbin/policy-rc.d
    if [ ! -e "$BASE/apt-updated" ]; then
        apt-get -o Acquire::Retries=5 update -qq >&2
        touch "$BASE/apt-updated"
    fi
    timeout 900 apt-get -o Acquire::Retries=5 -o Dpkg::Options::=--force-confold install -y -qq --no-install-recommends "$@" < /dev/null > "$LOGS/apt.log" 2>&1 ||
        { tail -40 "$LOGS/apt.log" >&2; return 1; }
}

wait_port() {
    for _ in $(seq 1 60); do
        if ss -Hltn "sport = :$1" | grep -q .; then return 0; fi
        sleep 0.5
    done
    say "nothing listens on port $1"
    tail -n 20 "$LOGS"/*.log >&2 || true
    return 1
}

stop_name() {
    pkill -x "$1" || true
    for _ in $(seq 1 60); do
        pgrep -x "$1" > /dev/null || return 0
        sleep 0.5
    done
    pkill -9 -x "$1" || true
    sleep 1
}

# ---------------------------------------------------------------- certificates
setup_certs() {
    local d=$BASE/certs
    [ -e "$d/ca.pem" ] && return 0
    mkdir -p "$d"
    chmod 755 "$d"
    openssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj "/CN=pGina test CA" \
        -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" \
        -keyout "$d/ca.key" -out "$d/ca.pem" 2> /dev/null
    openssl req -newkey rsa:2048 -nodes -subj "/CN=server.pgina.test" -keyout "$d/server.key" -out "$d/server.csr" 2> /dev/null
    cat > "$d/ext" <<EOF
basicConstraints=CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=DNS:server.pgina.test,DNS:dc.ad.pgina.test
crlDistributionPoints=URI:http://server.pgina.test:8080/ca.crl
EOF
    openssl x509 -req -in "$d/server.csr" -CA "$d/ca.pem" -CAkey "$d/ca.key" -CAcreateserial -days 30 \
        -extfile "$d/ext" -out "$d/server.pem" 2> /dev/null
    chmod 644 "$d/server.key"

    # The MySQL connector checks whether the certificate was revoked.
    mkdir -p "$d/www"
    touch "$d/index.txt"
    echo 01 > "$d/crlnumber"
    cat > "$d/ca.cnf" <<EOF
[ca]
default_ca = test
[test]
database = $d/index.txt
crlnumber = $d/crlnumber
default_md = sha256
default_crl_days = 30
EOF
    openssl ca -config "$d/ca.cnf" -gencrl -keyfile "$d/ca.key" -cert "$d/ca.pem" -out "$d/ca.crl.pem" 2> "$LOGS/ca.log" ||
        { cat "$LOGS/ca.log" >&2; return 1; }
    openssl crl -in "$d/ca.crl.pem" -outform DER -out "$d/www/ca.crl"
    setsid python3 -m http.server 8080 --directory "$d/www" < /dev/null > "$LOGS/crl.log" 2>&1 &
    wait_port 8080
}

# ---------------------------------------------------------------- MySQL
sql() { mysql --no-defaults -uroot -S "$BASE/mysql/sock" -N -B "$@"; }
sql2() { mysql --no-defaults -uroot -S "$BASE/mysql2/sock" -N -B "$@"; }

start_mysql() {
    local d=$BASE/$1; shift
    mysqld --no-defaults --user=root --datadir="$d/data" --socket="$d/sock" --pid-file="$d/pid" \
        --bind-address=0.0.0.0 --mysqlx=OFF --skip-log-bin --innodb-buffer-pool-size=64M \
        --secure-file-priv=NULL --log-error="$LOGS/$(basename "$d").log" --daemonize "$@" ||
        { tail -30 "$LOGS/$(basename "$d").log" >&2; return 1; }
}

start_mysql_main() {
    start_mysql mysql --port=3306 --ssl-ca="$BASE/certs/ca.pem" --ssl-cert="$BASE/certs/server.pem" --ssl-key="$BASE/certs/server.key"
}

setup_mysql() {
    apt_install mysql-server-core-8.0 mysql-client-core-8.0 python3-bcrypt
    apparmor_parser -R /etc/apparmor.d/usr.sbin.mysqld 2> /dev/null || true
    for d in mysql mysql2; do
        mkdir -p "$BASE/$d"
        mysqld --no-defaults --user=root --secure-file-priv=NULL --initialize-insecure --datadir="$BASE/$d/data" 2> "$LOGS/$d-init.log" ||
            { cat "$LOGS/$d-init.log" >&2; return 1; }
    done
    start_mysql_main
    start_mysql mysql2 --port=3307 --tls-version=

    local hashes
    hashes=$(python3 - "$PW" <<'EOF'
import base64, hashlib, sys, bcrypt
pw = sys.argv[1].encode()
salt = b"testsalt"
def h(name): return hashlib.new(name, pw).hexdigest()
def s(name): return (hashlib.new(name, pw + salt).digest() + salt).hex()
def kdf(name, salt): return hashlib.pbkdf2_hmac(name, pw, salt, 10000)
def ab(b): return base64.b64encode(b).decode().rstrip("=").replace("+", ".")
rows = [
    ("pgtnone", "NONE", sys.argv[1]),
    ("pgtmd5", "MD5", h("md5")),
    ("pgtsha1", "SHA1", h("sha1")),
    ("pgtsha256", "SHA256", h("sha256")),
    ("pgtssha512", "SSHA512", s("sha512")),
    ("pgtoutsider", "SHA256", h("sha256")),
    ("pgtbcrypt", "BCRYPT", bcrypt.hashpw(pw, bcrypt.gensalt(8)).decode()),
    ("pgtpbkdf2", "PBKDF2", "pbkdf2_sha256$10000$testsalt$" + base64.b64encode(kdf("sha256", salt)).decode()),
    ("pgtpasslib", "PBKDF2", "$pbkdf2-sha512$10000$" + ab(salt) + "$" + ab(kdf("sha512", salt))),
]
for i, (u, m, v) in enumerate(rows, 1):
    print(f"INSERT INTO users VALUES ({i}, '{u}', '{m}', '{v}');")
    if u != "pgtoutsider":
        print(f"INSERT INTO usergroup VALUES ({i}, 1);")
EOF
)
    for client in sql sql2; do
        $client <<EOF
CREATE DATABASE account_db;
CREATE USER 'pgina'@'%' IDENTIFIED WITH caching_sha2_password BY '$PW';
GRANT ALL ON account_db.* TO 'pgina'@'%';
USE account_db;
CREATE TABLE users (user_id INT PRIMARY KEY, user_name VARCHAR(128) NOT NULL UNIQUE, hash_method VARCHAR(16) NOT NULL, password TEXT NOT NULL);
CREATE TABLE account_groups (group_id INT PRIMARY KEY, group_name VARCHAR(128));
CREATE TABLE usergroup (user_id INT, group_id INT);
INSERT INTO account_groups VALUES (1, 'staff'), (2, 'other');
$hashes
CREATE TABLE pGinaLog (TimeStamp DATETIME, Host TINYTEXT, Ip VARCHAR(15), Machine TINYTEXT, Message TEXT);
CREATE TABLE sessions (dbid BIGINT NOT NULL AUTO_INCREMENT, loginstamp DATETIME NOT NULL,
  logoutstamp DATETIME NOT NULL, username TEXT NOT NULL, machine TEXT NOT NULL, ipaddress TEXT NOT NULL, INDEX (dbid));
SET SESSION sql_mode = '';
INSERT INTO sessions VALUES (NULL, '2020-01-01', 0, 'pgtlegacy', 'OLDMACHINE', '10.0.0.1');
EOF
    done
    say "$(mysqld --version)"
}

# ---------------------------------------------------------------- OpenLDAP
start_ldap() {
    setsid /usr/sbin/slapd -f "$BASE/ldap/slapd.conf" -h "ldap://0.0.0.0:389/ ldaps://0.0.0.0:636/" -d 256 \
        < /dev/null >> "$LOGS/slapd.log" 2>&1 &
    wait_port 389
    wait_port 636
}

setup_ldap() {
    apt_install slapd ldap-utils
    local d=$BASE/ldap
    mkdir -p "$d/data"
    cat > "$d/slapd.conf" <<EOF
include /etc/ldap/schema/core.schema
include /etc/ldap/schema/cosine.schema
include /etc/ldap/schema/nis.schema
include /etc/ldap/schema/inetorgperson.schema
pidfile $d/slapd.pid
modulepath /usr/lib/ldap
moduleload back_mdb
moduleload ppolicy
TLSCACertificateFile $BASE/certs/ca.pem
TLSCertificateFile $BASE/certs/server.pem
TLSCertificateKeyFile $BASE/certs/server.key
database mdb
maxsize 104857600
suffix "dc=pgina,dc=test"
rootdn "cn=admin,dc=pgina,dc=test"
rootpw $PW
directory $d/data
overlay ppolicy
ppolicy_default "cn=default,ou=policies,dc=pgina,dc=test"
access to attrs=userPassword by self write by anonymous auth by * none
access to * by * read
EOF
    start_ldap
    local b="dc=pgina,dc=test" hash
    hash=$(slappasswd -s "$PW")
    {
        printf 'dn: %s\nobjectClass: dcObject\nobjectClass: organization\no: test\ndc: pgina\n\n' "$b"
        for ou in people groups policies; do
            printf 'dn: ou=%s,%s\nobjectClass: organizationalUnit\nou: %s\n\n' "$ou" "$b" "$ou"
        done
        printf 'dn: cn=default,ou=policies,%s\nobjectClass: pwdPolicy\nobjectClass: person\ncn: default\nsn: default\npwdAttribute: userPassword\npwdMinLength: 10\npwdCheckQuality: 1\n\n' "$b"
        for u in pgtalice pgtbob pgtcarol pgtdave pgtreader; do
            printf 'dn: uid=%s,ou=people,%s\nobjectClass: inetOrgPerson\nuid: %s\ncn: Full %s\nsn: %s\nuserPassword: %s\n\n' "$u" "$b" "$u" "$u" "$u" "$hash"
        done
        printf 'dn: cn=staff,ou=groups,%s\nobjectClass: groupOfNames\ncn: staff\nmember: uid=pgtalice,ou=people,%s\n\n' "$b" "$b"
        printf 'dn: cn=posix,ou=groups,%s\nobjectClass: posixGroup\ncn: posix\ngidNumber: 5000\nmemberUid: pgtalice\n\n' "$b"
    } | ldapadd -x -H ldap://127.0.0.1 -D "cn=admin,$b" -w "$PW" > /dev/null
    say "$(/usr/sbin/slapd -VV 2>&1 | head -1 || true)"
}

# ---------------------------------------------------------------- FreeRADIUS
start_radius() {
    setsid freeradius -f -l stdout < /dev/null >> "$LOGS/freeradius.log" 2>&1 &
    for _ in $(seq 1 60); do
        if ss -Hlun "sport = :1812" | grep -q .; then return 0; fi
        sleep 0.5
    done
    cat "$LOGS/freeradius.log" >&2
    return 1
}

setup_radius() {
    apt_install freeradius
    local d=/etc/freeradius/3.0
    cat > "$d/clients.conf" <<EOF
client any {
    ipaddr = 0.0.0.0/0
    secret = "$PW"
    require_message_authenticator = no
}
EOF
    cat > "$d/mods-config/files/authorize" <<EOF
pgtrad Cleartext-Password := "$PW"
    Filter-Id = "staff",
    Class = "team-blue",
    Service-Type = Administrative-User,
    Cisco-AVPair = "shell:priv-lvl=15"

pgtblocked Auth-Type := Reject
    Reply-Message := "blocked by the test server"
EOF
    rm -f "$d/sites-enabled/"* "$d/mods-enabled/eap"
    cat > "$d/sites-enabled/pgina" <<'EOF'
server pgina {
    listen {
        type = auth
        ipaddr = *
        port = 1812
    }
    listen {
        type = acct
        ipaddr = *
        port = 1813
    }
    authorize {
        files
        pap
    }
    authenticate {
        Auth-Type PAP {
            pap
        }
    }
    preacct {
        acct_unique
    }
    accounting {
        detail
    }
    post-auth {
        update reply {
            &Message-Authenticator := 0x00
        }
        Post-Auth-Type REJECT {
            update reply {
                &Message-Authenticator := 0x00
            }
        }
    }
}
EOF
    timeout 60 freeradius -XC < /dev/null > "$LOGS/freeradius-check.log" 2>&1 || { tail -40 "$LOGS/freeradius-check.log" >&2; return 1; }
    start_radius
    say "$(freeradius -v 2>&1 | head -1 || true)"
}

# ---------------------------------------------------------------- OpenSSH
start_sshd() {
    local name=$1 port=$2; shift 2
    /usr/sbin/sshd -f /dev/null -E "$LOGS/sshd-$name.log" -o "Port=$port" -o "PidFile=$BASE/ssh/$name.pid" \
        -o "HostKey=$BASE/ssh/hostkey" -o UsePAM=yes -o LogLevel=VERBOSE -o MaxStartups=100 "$@"
    wait_port "$port"
}

setup_ssh() {
    apt_install openssh-server gcc libc6-dev libpam0g-dev
    local d=$BASE/ssh
    mkdir -p "$d" /run/sshd
    ssh-keygen -q -t rsa -b 3072 -N "" -f "$d/hostkey"
    ssh-keygen -q -t rsa -b 2048 -N "" -f "$d/otherkey"
    for u in pgtssh pgtutf8 pgttwice; do useradd -m -s /bin/bash "$u"; done
    printf 'pgtssh:%s\npgttwice:%s\npgtutf8:%s\xc3\xa9\xe2\x82\xac\n' "$PW" "$PW" "$PW" | chpasswd

    # A PAM module that asks the user pgttwice for a second secret after the
    # password, like a one-time code.  It accepts the password again, so that a
    # logon succeeds only if the client sends the password a second time.
    cat > "$d/pam_again.c" <<'EOF'
#include <security/pam_modules.h>
#include <security/pam_ext.h>
#include <stdlib.h>
#include <string.h>
int pam_sm_authenticate(pam_handle_t *h, int flags, int argc, const char **argv) {
    char *answer = NULL;
    const char *user = NULL;
    if (pam_get_user(h, &user, NULL) != PAM_SUCCESS || !user) return PAM_AUTH_ERR;
    if (strcmp(user, "pgttwice") != 0) return PAM_SUCCESS;
    if (pam_prompt(h, PAM_PROMPT_ECHO_OFF, &answer, "Second code: ") != PAM_SUCCESS || !answer) return PAM_AUTH_ERR;
    int ok = argc > 0 && strcmp(answer, argv[0]) == 0;
    free(answer);
    return ok ? PAM_SUCCESS : PAM_AUTH_ERR;
}
int pam_sm_setcred(pam_handle_t *h, int flags, int argc, const char **argv) { return PAM_SUCCESS; }
EOF
    gcc -shared -fPIC -o "$d/pam_again.so" "$d/pam_again.c" -lpam
    cat > /etc/pam.d/sshd <<EOF
auth requisite pam_unix.so nodelay
auth required $d/pam_again.so $PW
account required pam_permit.so
session required pam_permit.so
EOF
    start_sshd password 2201 -o PasswordAuthentication=yes -o KbdInteractiveAuthentication=no
    start_sshd kbd 2202 -o PasswordAuthentication=no -o KbdInteractiveAuthentication=yes
    cp "$d/hostkey.pub" "$OUT/ssh_host.pub"
    cp "$d/otherkey.pub" "$OUT/ssh_other.pub"
    ssh-keygen -lf "$d/hostkey.pub" | awk '{print $2}' > "$OUT/ssh_fingerprint"
    say "$(ssh -V 2>&1)"
}

# ---------------------------------------------------------------- Samba AD
start_samba() {
    samba -D
    wait_port 636
    wait_port 445
}

ad_modify() { printf 'dn: CN=%s,CN=Users,DC=ad,DC=pgina,DC=test\nchangetype: modify\nreplace: %s\n%s: %s\n' "$1" "$2" "$2" "$3" | ldbmodify -H /var/lib/samba/private/sam.ldb > /dev/null; }

setup_ad() {
    apt_install samba-ad-dc samba-ad-provision ldb-tools winbind krb5-user ldap-utils
    rm -f /etc/samba/smb.conf
    local ip
    ip=$(hostname -I | awk '{print $1}')
    echo "$ip dc.ad.pgina.test dc" >> /etc/hosts
    install -m 600 "$BASE/certs/server.key" "$BASE/certs/samba.key"
    samba-tool domain provision --server-role=dc --use-rfc2307 --dns-backend=NONE \
        --realm=AD.PGINA.TEST --domain=PGTAD --host-name=dc --host-ip="$ip" --adminpass="$PW" \
        --option="tls enabled = yes" --option="tls keyfile = $BASE/certs/samba.key" \
        --option="tls certfile = $BASE/certs/server.pem" --option="tls cafile = $BASE/certs/ca.pem" \
        --option="log file = $LOGS/samba.log" > "$LOGS/samba-provision.log" 2>&1 ||
        { tail -40 "$LOGS/samba-provision.log" >&2; return 1; }
    cp /var/lib/samba/private/krb5.conf /etc/krb5.conf
    samba-tool domain passwordsettings set --min-pwd-age=0 --history-length=0 --account-lockout-threshold=3 > /dev/null
    for u in pgtad pgtadout pgtadchange pgtaddisabled pgtadmust pgtadexpired pgtadlocked; do
        samba-tool user create "$u" "$PW" > /dev/null
    done
    samba-tool group add team > /dev/null
    samba-tool group add company > /dev/null
    samba-tool group addmembers team pgtad > /dev/null
    samba-tool group addmembers company team > /dev/null
    samba-tool user disable pgtaddisabled > /dev/null
    ad_modify pgtadmust pwdLastSet 0
    ad_modify pgtadexpired accountExpires 130000000000000000
    start_samba
    for _ in 1 2 3 4; do
        LDAPTLS_REQCERT=never ldapsearch -x -H ldaps://127.0.0.1 -D "CN=pgtadlocked,CN=Users,DC=ad,DC=pgina,DC=test" \
            -w wrong-password-1 -b "" -s base dn >> "$LOGS/lockout.log" 2>&1 || true
        sleep 1.2  # Samba counts at most one failure per second
    done
    tail -2 "$LOGS/lockout.log" >&2 || true
    say "$(samba --version)"
}

# ---------------------------------------------------------------- commands
cmd=$1; shift
case $cmd in
setup)
    PW=$1 OUT=$2; shift 2
    echo "$PW" > "$BASE/pw"
    apt_install openssl iproute2 procps python3
    setup_certs
    cp "$BASE/certs/ca.pem" "$BASE/certs/server.pem" "$OUT/"
    for s in "$@"; do
        say "setting up $s"
        "setup_$s"
    done
    ;;
sql) sql account_db -e "$1" ;;
stop)
    case $1 in
    mysql) kill "$(cat "$BASE/mysql/pid")"; while kill -0 "$(cat "$BASE/mysql/pid" 2> /dev/null)" 2> /dev/null; do sleep 0.5; done ;;
    ldap) stop_name slapd ;;
    radius) stop_name freeradius ;;
    ad) stop_name samba ;;
    esac
    ;;
start)
    case $1 in
    mysql) start_mysql_main ;;
    ldap) start_ldap ;;
    radius) start_radius ;;
    ad) start_samba ;;
    esac
    ;;
show)
    case $1 in
    accounting) cat /var/log/freeradius/radacct/*/detail-* 2> /dev/null || true ;;
    sshlog) cat "$LOGS/sshd-$2.log" ;;
    ldaphash)
        ldapsearch -LLL -o ldif-wrap=no -x -H ldap://127.0.0.1 -D "cn=admin,dc=pgina,dc=test" -w "$(cat "$BASE/pw")" \
            -b "uid=$2,ou=people,dc=pgina,dc=test" userPassword | sed -n 's/^userPassword:: //p' | base64 -d
        echo ;;
    esac
    ;;
logs)
    cp -r "$LOGS/." "$1/" || true
    ;;
esac
