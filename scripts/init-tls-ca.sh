#!/bin/sh
# Belső CA + önaláírt tanúsítvány generálása Family OS-hez
# Használat: ./scripts/init-tls-ca.sh [hostname] [lan-ip]
#   hostname: a cert CN-je és a SAN-listába felvett első DNS-név.
#             Alapérték family-os.local (kanonikus hosztnév — 08-android-port-terv-full.md
#             2. szakasz "Kanonikus hosztnév": a .local mDNS-kompatibilis, a .lan NEM;
#             a .lan a meglévő hívók, pl. a CI playwright-fullstack job, kompatibilitása
#             miatt marad a SAN-ban).
#   lan-ip:   a szerver statikus/DHCP-foglalt LAN-IP-je. NEM hardcode-olt — env-változóval
#             (LAN_IP) vagy második pozícionális paraméterrel is átadható. Az Android-kliens
#             (M3.3) az mDNS-találat vagy a "Szerver címe" képernyőn kézzel megadott IP-re
#             csatlakozik, ezért a cert SAN-jának tartalmaznia KELL ezt az IP-t (2. szakasz
#             "TLS SAN", M3-b), különben a TLS-kézfogás elbukik.
# Eredmény: docker/nginx/certs/family-os.crt és family-os.key
#
# A SAN MINDIG tartalmazza — a hívó paraméterétől függetlenül — a
# family-os.local és family-os.lan DNS-neveket (Android-port 08-terv, 2.
# szakasz: a .local az mDNS-kompatibilis kanonikus név, a .lan a meglévő
# default kompatibilitása miatt marad benne), valamint a localhost/127.0.0.1-et.

set -e

HOSTNAME="${1:-family-os.local}"
LAN_IP="${2:-${LAN_IP:-}}"
CERTS_DIR="docker/nginx/certs"
mkdir -p "$CERTS_DIR"

echo "Generating CA key and certificate..."
openssl genrsa -out "$CERTS_DIR/ca.key" 4096
openssl req -new -x509 -days 3650 -key "$CERTS_DIR/ca.key" \
  -out "$CERTS_DIR/ca.crt" \
  -subj "/C=HU/O=Family OS/CN=Family OS Internal CA"

echo "Generating server key and CSR..."
openssl genrsa -out "$CERTS_DIR/family-os.key" 2048
openssl req -new -key "$CERTS_DIR/family-os.key" \
  -out "$CERTS_DIR/family-os.csr" \
  -subj "/C=HU/O=Family OS/CN=$HOSTNAME"

echo "Signing server certificate with CA..."

# SAN-lista összeállítása duplikátum-mentesen (a $HOSTNAME egybeeshet valamelyik
# fix névvel, pl. "localhost"-tal a CI-hívásban).
dns_names=""
add_dns() {
  case ",$dns_names," in
    *",$1,"*) ;;
    *) dns_names="${dns_names:+$dns_names,}$1" ;;
  esac
}
add_dns "$HOSTNAME"
add_dns "family-os.local"
add_dns "family-os.lan"
add_dns "localhost"

SAN=""
for n in $(echo "$dns_names" | tr ',' ' '); do
  SAN="${SAN:+$SAN,}DNS:$n"
done
SAN="$SAN,IP:127.0.0.1"
if [ -n "$LAN_IP" ]; then
  SAN="$SAN,IP:$LAN_IP"
  echo "LAN_IP megadva — a cert SAN tartalmazni fogja: IP:$LAN_IP"
else
  echo "WARNING: nincs LAN-IP megadva (2. arg vagy LAN_IP env) - a cert SAN nem fog" >&2
  echo "         IP-t tartalmazni. Az Android natív kliens (M3.3) az mDNS-talalat vagy a" >&2
  echo "         kezzel megadott IP-re csatlakozik, es a TLS-kezfogas elbukik, ha a SAN nem" >&2
  echo "         tartalmazza azt az IP-t." >&2
fi

cat > "$CERTS_DIR/ext.cnf" << EOF
[v3_req]
subjectAltName = $SAN
EOF

openssl x509 -req -days 3650 \
  -in "$CERTS_DIR/family-os.csr" \
  -CA "$CERTS_DIR/ca.crt" \
  -CAkey "$CERTS_DIR/ca.key" \
  -CAcreateserial \
  -out "$CERTS_DIR/family-os.crt" \
  -extfile "$CERTS_DIR/ext.cnf" \
  -extensions v3_req

rm -f "$CERTS_DIR/family-os.csr" "$CERTS_DIR/ext.cnf"

echo ""
echo "Done! Files created:"
echo "  $CERTS_DIR/ca.crt       — telepítsd minden háztartási eszközre"
echo "  $CERTS_DIR/family-os.crt — nginx szerver tanúsítvány"
echo "  $CERTS_DIR/family-os.key — nginx privát kulcs (tartsd titokban!)"
echo ""
echo "CA telepítés útmutató: docs/DELIVERY.md #TLS"
