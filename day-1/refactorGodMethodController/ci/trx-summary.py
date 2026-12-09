#!/usr/bin/env python3
"""Print a Markdown summary of every .trx file under a directory (used for the GitHub step summary)."""
import pathlib
import sys
import xml.etree.ElementTree as ET

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
root_dir = pathlib.Path(sys.argv[1])
title = sys.argv[2] if len(sys.argv) > 2 else "Test results"

print(f"## {title}\n")
files = sorted(root_dir.rglob("*.trx"))
if not files:
    print("No TRX files were produced (the build or test run failed before tests executed).")
    sys.exit(0)

for trx in files:
    doc = ET.parse(trx).getroot()
    counters = doc.find("t:ResultSummary/t:Counters", NS)
    storage = doc.find("t:TestDefinitions/t:UnitTest", NS)
    assembly = pathlib.Path(storage.get("storage")).name if storage is not None else trx.name
    print(f"### {assembly}\n")
    print(f"Total {counters.get('total')} | Passed {counters.get('passed')} | Failed {counters.get('failed')}\n")
    print("| Result | Test | Failure |")
    print("|---|---|---|")
    for result in sorted(doc.iterfind("t:Results/t:UnitTestResult", NS), key=lambda r: r.get("testName")):
        message = result.find("t:Output/t:ErrorInfo/t:Message", NS)
        reason = " ".join((message.text or "").split())[:160] if message is not None else ""
        icon = "✅" if result.get("outcome") == "Passed" else "❌"
        print(f"| {icon} {result.get('outcome')} | `{result.get('testName').split('.')[-1]}` | {reason.replace('|', '/')} |")
    print()
