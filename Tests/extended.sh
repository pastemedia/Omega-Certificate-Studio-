#!/usr/bin/env bash
# Run from the repository root after dotnet restore Tests.
set -eu
QA_BATCH=$(mktemp -d)
export QA_BATCH
export QA_LARGE="$QA_BATCH/legacy.certstudio"
export PRESS_QA="$QA_BATCH"
cp Tests/press-fixtures.py Tests/press-verify.py "$QA_BATCH/"
cp Tests/fixtures.py Tests/verify.py Tests/scan.py "$QA_BATCH/"
(
 cd "$QA_BATCH"
 python fixtures.py
 python press-fixtures.py
 python - <<'PY'
import base64, json, zipfile, pathlib
scan = base64.b64encode(pathlib.Path('fixtures/scan.bmp').read_bytes()).decode()
with zipfile.ZipFile('legacy.certstudio','w',zipfile.ZIP_DEFLATED) as z:
 with z.open("design.json","w") as out:
  doc={'Width':297,'Height':210,'Layers':[{'Kind':'Image','Value':str(i),'W':90,'H':14} for i in range(10)],
       'Assets':{str(i):scan for i in range(10)}}
  for piece in json.JSONEncoder().iterencode(doc):out.write(piece.encode())
PY
)
dotnet run -c Release --project Tests --no-restore -p:UseSharedCompilation=false
cd "$QA_BATCH"
python verify.py
python press-verify.py
python scan.py
pdfsig batch.pdf > signature.txt
grep 'Signature is Valid' signature.txt
python - <<'PY'
from pathlib import Path
s=Path("batch.pdf").read_bytes()
assert b'/MediaBox' in s
Path("changed.pdf").write_bytes(s.replace(b'/MediaBox',b'/MediaBax',1))
PY
pdfsig changed.pdf > changed.txt || true
grep 'Signature is Invalid' changed.txt
echo "Synthetic test files in $QA_BATCH"
