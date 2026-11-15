#!/usr/bin/env bash
set -e

mkdir -p out
SDK_DIR=$(dotnet --list-sdks | awk 'NR==1 {gsub(/[\[\]]/,"",$2); print $2"/"$1}')
PACK_ROOT=$(dirname "$(dirname "$SDK_DIR")")/packs/Microsoft.NETCore.App.Ref
REF_DIR=$(ls -d "$PACK_ROOT"/8.*/ref/net8.0 | tail -n 1)

REF_ARGS=""
for f in "$REF_DIR"/*.dll; do
    case "$(basename "$f")" in
        System.Collections.dll|System.Collections.Concurrent.dll|System.Collections.Immutable.dll|System.Linq*.dll|System.Text.Json.dll) continue ;;
    esac
    REF_ARGS="$REF_ARGS -r:$f"
done

dotnet exec "$SDK_DIR/Roslyn/bincore/csc.dll" -nologo -nullable:enable -out:out/ConviTEC.dll $REF_ARGS *.cs
printf '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}\n' > out/ConviTEC.runtimeconfig.json
dotnet out/ConviTEC.dll "$@"
