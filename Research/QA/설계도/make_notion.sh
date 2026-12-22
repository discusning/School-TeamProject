#!/usr/bin/env bash
# 노션에 붙여넣을 QA 보고서 양식(마크다운) 만들기. versions/{버전}.js 만 읽음 (보고서 PDF와 같은 항목)
# 사용: bash make_notion.sh 261222
#  → Research/QA/{버전}/노션_QA보고서_양식_{버전}.md
#  HIVE_OUT 이 있으면 그 폴더에도 복사 (예: HIVE_OUT=C:/Obsidian/Hive/프로젝트/프로토콜/결과)
set -e
V="$1"
[ -z "$V" ] && { echo "버전을 적어 주세요. 예: bash make_notion.sh 261222"; exit 1; }
HERE="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
[ -f "$HERE/versions/$V.js" ] || { echo "versions/$V.js 가 없습니다."; exit 1; }
CHROME="/c/Program Files/Google/Chrome/Application/chrome.exe"
OUT="$HERE/../$V"; mkdir -p "$OUT"
F="$OUT/노션_QA보고서_양식_$V.md"
PROF="$(mktemp -d)"
"$CHROME" --headless=new --disable-gpu --virtual-time-budget=2000 --user-data-dir="$PROF" \
  --dump-dom "file:///$HERE/qa_notion.html?v=$V" 2>/dev/null > "$PROF/dom.html"
# <pre id="out"> 안쪽만 꺼내 HTML 글자 되돌림
sed -n '/<pre id="out">/,/<\/pre>/p' "$PROF/dom.html" | sed 's#.*<pre id="out">##; s#</pre>.*##' \
  | sed 's/&lt;/</g; s/&gt;/>/g; s/&quot;/"/g; s/&#39;/'"'"'/g; s/&amp;/\&/g' > "$F"
rm -rf "$PROF"
grep -q '^ERROR' "$F" && { cat "$F"; exit 1; }
[ -n "${HIVE_OUT:-}" ] && cp "$F" "$HIVE_OUT/"
echo "완료: $F"
