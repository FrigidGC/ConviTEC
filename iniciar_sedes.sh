#!/usr/bin/env bash
# Levanta las 4 sedes en segundo plano; los logs quedan en logs/<SEDE>.log. Ctrl+C las detiene.
# Uso: ./iniciar_sedes.sh [rabbitHost] [rabbitUser] [rabbitPass]
HOST="${1:-localhost}"; USUARIO="${2:-guest}"; CLAVE="${3:-guest}"
cd "$(dirname "$0")" || exit 1
mkdir -p logs
dotnet build -nologo -v q || exit 1
pids=()
for sede in LIB ALA SJO LIM; do
  dotnet run --no-build -- --sede="$sede" --rabbitHost="$HOST" --rabbitUser="$USUARIO" --rabbitPass="$CLAVE" > "logs/$sede.log" 2>&1 &
  pids+=($!)
  echo "Sede $sede iniciada (PID $!) -> logs/$sede.log"
done
trap 'kill "${pids[@]}" 2>/dev/null; exit 0' INT TERM
wait
