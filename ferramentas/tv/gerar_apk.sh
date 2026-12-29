#!/bin/sh
# Recria assets/tv/noah-tv.apk (icone, aviso e abertura direta) e noah-controle.apk (abre ao ligar
# o controle), que o Noah instala no Fire TV. So e preciso ao mudar esta pasta. Debian/Ubuntu:
#   apt install aapt apksigner zipalign dalvik-exchange libandroid-23-java default-jdk
# A chave e criada na primeira vez e fica fora do repositorio. Com outra chave, o Noah
# remove o aplicativo antigo da TV antes de instalar o novo.
set -e
cd "$(dirname "$0")"
JAR=${ANDROID_JAR:-/usr/lib/android-sdk/platforms/android-23/android.jar}
CHAVE=${NOAH_TV_CHAVE:-$HOME/.noah-tv.keystore}
SAIDA=$(cd ../.. && pwd)/assets/tv
[ -f "$CHAVE" ] || keytool -genkeypair -keystore "$CHAVE" -storepass noahplay -alias noah \
  -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Noah Play"
mkdir -p "$SAIDA"

montar() { # pasta do aplicativo, nome do apk
  T=$(mktemp -d)
  mkdir "$T/gen" "$T/classes"
  (cd "$1"
  aapt package -f -m -J "$T/gen" -M AndroidManifest.xml -S res -I "$JAR" -F "$T/base.apk"
  javac -nowarn -encoding UTF-8 -source 8 -target 8 -bootclasspath "$JAR" -d "$T/classes" \
    $(find src "$T/gen" -name '*.java'))
  dalvik-exchange --dex --output="$T/classes.dex" "$T/classes"
  (cd "$T" && aapt add base.apk classes.dex >/dev/null)
  zipalign -f 4 "$T/base.apk" "$T/pronto.apk"
  apksigner sign --ks "$CHAVE" --ks-pass pass:noahplay --min-sdk-version 21 --out "$T/assinado.apk" "$T/pronto.apk"
  cp "$T/assinado.apk" "$SAIDA/$2"
  rm -rf "$T"
  echo "assets/tv/$2 pronto"
}
montar . noah-tv.apk
montar controle noah-controle.apk
