#!/usr/bin/env bash
# QA 보고서 + 안내서 만들기 (버전마다 2개 파일)
# 사용: bash make_qa.sh 261222
#  1) versions/{버전}.js 로 PDF 2개를 만든다 → Research/QA/{버전}/
#     - 프로토콜_QA_보고서_{버전}.pdf  (적는 칸만)
#     - 프로토콜_QA_안내서_{버전}.pdf  (적는 법)
#  2) 하이브 결과 폴더에도 복사한다. 공유 폴더에는 직접 쓰지 않는다 (하이브 /hive push가 복사, 2026-12-20 수정)
#  versions/{버전}.js 에 `flow: true` 가 있으면 쪽 수 제한 없는 틀(qa_*2.html)을 쓴다.
set -e
V="$1"
[ -z "$V" ] && { echo "버전을 적어 주세요. 예: bash make_qa.sh 261222"; exit 1; }

HERE="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
[ -f "$HERE/versions/$V.js" ] || { echo "versions/$V.js 가 없습니다."; exit 1; }

CHROME="/c/Program Files/Google/Chrome/Application/chrome.exe"
OUT="$HERE/../$V"
HIVE_OUT="${HIVE_OUT:-}"   # 예: C:/Obsidian/Hive/프로젝트/프로토콜/결과 (있으면 복사)
SUF=""
grep -q 'flow: *true' "$HERE/versions/$V.js" && SUF="2"
mkdir -p "$OUT"

for kind in report:보고서 guide:안내서; do
  f="${kind%%:*}"; name="${kind##*:}"
  PROF="$(mktemp -d)"
  "$CHROME" --headless=new --disable-gpu --no-pdf-header-footer --virtual-time-budget=2000 \
    --user-data-dir="$PROF" \
    --print-to-pdf="$OUT/프로토콜_QA_${name}_$V.pdf" "file:///$HERE/qa_${f}${SUF}.html?v=$V" 2>/dev/null
  rm -rf "$PROF"
  [ -n "$HIVE_OUT" ] && cp "$OUT/프로토콜_QA_${name}_$V.pdf" "$HIVE_OUT/"
done
echo "완료: $OUT"
ls "$OUT"
