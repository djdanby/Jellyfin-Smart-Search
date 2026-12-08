#!/bin/bash
# Baut Hashtag Search ohne Internet/NuGet gegen die Jellyfin-Pakete im Ordner offline-packages/.
# Aufruf aus dem Projektordner:  bash tools/build-offline.sh
set -e
SRC="$(cd "$(dirname "$0")/.." && pwd)"
B="$(mktemp -d)"
mkdir -p "$B/libs" && for f in "$SRC"/offline-packages/*.nupkg; do unzip -q -o "$f" 'lib/*' -d "$B/libs/$(basename "$f" .nupkg)"; done
cp -r "$SRC/Jellyfin.Plugin.HashtagSearch/." "$B/src/" 2>/dev/null || { mkdir -p "$B/src"; cp -r "$SRC/Jellyfin.Plugin.HashtagSearch/." "$B/src/"; }
rm -rf "$B/src/bin" "$B/src/obj"
cd "$B/src"
python3 - "$B/libs" <<'PY'
import re,glob,sys
p='Jellyfin.Plugin.HashtagSearch.csproj'; s=open(p).read()
s=re.sub(r'\s*<PackageReference Include="Jellyfin\.[^"]+"[^>]*/>','',s)
s=re.sub(r'\s*<PackageReference Include="Jellyfin\.[^"]+"[^>]*>.*?</PackageReference>','',s,flags=re.S)
refs=''.join(f'\n    <Reference Include="{d.split("/")[-1][:-4]}"><HintPath>{d}</HintPath><Private>false</Private></Reference>' for d in sorted(glob.glob(sys.argv[1]+'/**/*.dll',recursive=True)))
s=s.replace('</Project>',f'  <ItemGroup>{refs}\n  </ItemGroup>\n</Project>')
open(p,'w').write(s)
PY
dotnet build -c Release -o "$B/out" 2>&1 | grep -E " error |Build succeeded" | sort -u
VER=$(python3 -c "import json;print(json.load(open('$SRC/meta.json',encoding='utf-8'))['version'])")
OUT="$SRC/dist/HashtagSearch_$VER"
rm -rf "$OUT" && mkdir -p "$OUT"
cp "$B/out/Jellyfin.Plugin.HashtagSearch.dll" "$SRC/meta.json" "$SRC/logo.png" "$OUT/"
(cd "$OUT" && rm -f "../hashtagsearch_$VER.zip" && zip -q -j "../hashtagsearch_$VER.zip" Jellyfin.Plugin.HashtagSearch.dll meta.json logo.png)
rm -rf "$B"
echo "Fertig: dist/hashtagsearch_$VER.zip"
