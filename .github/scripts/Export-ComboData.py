import csv
import json
import sys
from pathlib import Path

actions_path, categories_path, output_path = map(Path, sys.argv[1:4])
with categories_path.open(encoding="utf-8-sig", newline="") as f:
    reader = csv.DictReader(f)
    job_names = list(reader.fieldnames)[2:]
    categories = {
        int(row["#"]): sum(1 << i for i, name in enumerate(job_names)
                          if not name.startswith("Unknown") and row[name] == "True")
        for row in reader
    }
with actions_path.open(encoding="utf-8-sig", newline="") as f:
    actions = list(csv.DictReader(f))
result = []
focus = {*range(15989,16005),16459,16460,25748,25749,25750,36918,36919,25753,36925,16146,16147,16150,36937,36938,36939,
         75,78,84,86,87,88,3554,3556,3539,36952,36953,36954,36955,
         *range(34606,34620),7504,7512,7516,7525,7526,7527,7528,7529,16530,25858}
for row in actions:
    action_id = int(row["#"])
    player = row["IsPlayerAction"] == "True"
    pvp = row["IsPvP"] == "True"
    previous = int(row["ActionCombo"])
    item = dict(Id=action_id, Previous=previous, Level=int(row["ClassJobLevel"]),
                Jobs=categories.get(int(row["ClassJobCategory"]), 0),
                Icon=int(row["Icon"]), Player=player, PvP=pvp,
                Category=int(row["ActionCategory"]), ProcStatus=int(row["ActionProcStatus"]))
    result.append(item)
    if action_id in {7527,7528,7529,7530,37002,37003,45960,45961,45962}:
        print("FORECAST_COST " + json.dumps(dict(Id=action_id, Name=row["Name"], PvP=pvp,
              CostType=row.get("PrimaryCostType"), Cost=row.get("PrimaryCostValue")), ensure_ascii=True))
    if action_id in focus or (player and not pvp and previous > 0):
        print("COMBO_DATA " + json.dumps(dict(item, Name=row["Name"]), ensure_ascii=True))
output_path.write_text(json.dumps(result, separators=(",", ":")), encoding="utf-8")
print(f"Exported {len(result)} action rows with actual job-category masks.")
