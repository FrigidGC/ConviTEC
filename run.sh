#!/usr/bin/env bash
set -e

mkdir -p out
DLL="out/ConviTEC.dll"
CFG="out/ConviTEC.runtimeconfig.json"

recompilar=0
if [ ! -f "$DLL" ] || [ ! -f "$CFG" ] || [ "run.sh" -nt "$DLL" ]; then
    recompilar=1
else
    for cs in *.cs; do
        if [ "$cs" -nt "$DLL" ]; then
            recompilar=1
            break
        fi
    done
fi

if [ "$recompilar" -eq 1 ]; then
    SDK_LINE=$(dotnet --list-sdks | awk '/^8\./ {print; exit}')
    [ -z "$SDK_LINE" ] && SDK_LINE=$(dotnet --list-sdks | head -n 1)
    SDK_VER=$(echo "$SDK_LINE" | awk '{print $1}')
    SDK_BASE=$(echo "$SDK_LINE" | sed -n 's/.*\[\(.*\)\].*/\1/p')
    SDK_DIR="$SDK_BASE/$SDK_VER"
    PACK_ROOT="$(dirname "$SDK_BASE")/packs/Microsoft.NETCore.App.Ref"
    REF_DIR=$(ls -d "$PACK_ROOT"/8.*/ref/net8.0 | tail -n 1)

    REF_ARGS=""
    for f in "$REF_DIR"/*.dll; do
        case "$(basename "$f")" in
            System.Collections.dll|System.Collections.Concurrent.dll|System.Collections.Immutable.dll|System.Linq*.dll|System.Text.Json.dll) continue ;;
        esac
        REF_ARGS="$REF_ARGS -r:$f"
    done

    TMP_DLL="out/ConviTEC.$$.dll"
    dotnet exec "$SDK_DIR/Roslyn/bincore/csc.dll" -nologo -optimize+ -nullable:enable -out:"$TMP_DLL" $REF_ARGS *.cs
    mv -f "$TMP_DLL" "$DLL"
    printf '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}\n' > "$CFG"
fi

exec dotnet "$DLL" "$@"
