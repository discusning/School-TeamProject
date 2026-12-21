#!/usr/bin/env bash
# 받은 QA 보고서(후배가 낸 것)를 QA 보고서 틀에 채워 PDF로 만들기
# 사용: bash make_received.sh 261222 윤신재     (데이터 = received/261222_윤신재.js)
#  → Research/QA/{버전}/받은 보고서/QA_{버전}_{이름}.pdf
#  HIVE_OUT 이 있으면 하이브 결과 폴더에 C###_ 없이 같은 이름으로 복사 (예: HIVE_OUT=C:/Obsidian/Hive/프로젝트/프로토콜/결과)
#  데이터 파일 형식은 received/261222_윤신재.js 참고. 다른 사람 것은 같은 형식으로 새 파일을 만들어 같은 명령으로 돌림.
set -e
V="$1"; N="$2"
[ -z "$V" ] || [ -z "$N" ] && { echo "사용: bash make_received.sh 261222 윤신재"; exit 1; }
HERE="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
[ -f "$HERE/received/${V}_${N}.js" ] || { echo "received/${V}_${N}.js 가 없습니다."; exit 1; }
OUT="$HERE/../$V/받은 보고서"
mkdir -p "$OUT"
# 틀이 쓸 HTML 은 설계도 폴더에 임시로 만들지 않고, 쿼리로 데이터 파일을 지정함
TMPH="$HERE/_recv_${V}_${N}.html"
sed "s#R = P.get(\"r\") || (\"received/\" + V + \"_윤신재.js\")#R = \"received/${V}_${N}.js\"#; s#V = P.get(\"v\") || \"261222\"#V = \"${V}\"#" "$HERE/qa_received.html" > "$TMPH"
powershell -NoProfile -ExecutionPolicy Bypass -File "C:/Obsidian/Hive/scripts/edgepdf.ps1" -Html "$TMPH" -Pdf "$OUT/QA_${V}_${N}.pdf"
[ "${PNG:-}" = "1" ] && powershell -NoProfile -ExecutionPolicy Bypass -File "C:/Obsidian/Hive/scripts/edgepdf.ps1" -Html "$TMPH" -Png "$OUT/../_preview_${N}.png"
rm -f "$TMPH"
[ -n "${HIVE_OUT:-}" ] && cp "$OUT/QA_${V}_${N}.pdf" "$HIVE_OUT/"
echo "완료: $OUT/QA_${V}_${N}.pdf"
