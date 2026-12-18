"""Copy per-test TRX result files to where PublishTestResults@2 looks for them.

The MTP TRX merge relocates each test's result files to In/<relativeResultsDirectory>/<path>
and rewrites relativeResultsDirectory to match. The Azure Pipelines TRX reader ignores that
attribute and resolves In/<executionId>/<path>, so without this copy every merged attachment
is reported as missing and skipped.

Usage: python3 align-trx-result-files.py <report.trx>...
"""
from pathlib import Path, PurePosixPath
import shutil
import sys
import xml.etree.ElementTree as ET


def local_name(element):
    return element.tag.rsplit("}", 1)[-1]


def children(element, name):
    return (child for child in element.iter() if local_name(child) == name)


def confined(root, relative):
    parts = PurePosixPath(relative.replace("\\", "/"))
    if parts.is_absolute() or ".." in parts.parts or ":" in relative:
        return None
    path = (root / parts).resolve()
    return path if path.is_relative_to(root) else None


def align(report):
    tree = ET.parse(report)
    deployment = next(children(tree.getroot(), "Deployment"), None)
    run_root = deployment.get("runDeploymentRoot") if deployment is not None else None
    if not run_root:
        return 0
    in_root = confined(report.parent.resolve(), f"{run_root}/In")
    if in_root is None or not in_root.is_dir():
        return 0

    copied = 0
    for result in children(tree.getroot(), "UnitTestResult"):
        execution_id = result.get("executionId")
        directory = result.get("relativeResultsDirectory")
        if not execution_id or not directory or directory == execution_id:
            continue
        for result_file in children(result, "ResultFile"):
            path = result_file.get("path")
            if not path:
                continue
            source = confined(in_root, f"{directory}/{path}")
            destination = confined(in_root, f"{execution_id}/{path}")
            if source is None or destination is None or not source.is_file() or destination.exists():
                continue
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, destination)
            copied += 1
    return copied


def main(reports):
    for report in map(Path, reports):
        copied = align(report)
        print(f"Aligned {copied} per-test result file(s) in {report.name} with the Azure Pipelines layout.")


if __name__ == "__main__":
    main(sys.argv[1:])
