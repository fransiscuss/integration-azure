#!/usr/bin/env python3
import sys
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent.parent
INTEGRATIONS_DIR = ROOT / "integrations"
FACADE_CONFIG_DIR = ROOT / "functions" / "facade" / "config"


def main() -> int:
    errors = []

    if INTEGRATIONS_DIR.exists():
        for path in sorted(INTEGRATIONS_DIR.glob("*.yaml")):
            try:
                doc = yaml.safe_load(path.read_text()) or {}
            except yaml.YAMLError as exc:
                errors.append(f"{path.name}: invalid YAML - {exc}")
                continue

            required = ("name", "publisher", "subscriber", "env", "flow")
            for key in required:
                if key not in doc:
                    errors.append(f"{path.name}: missing '{key}'")

            for idx, entry in enumerate(doc.get("flow", [])):
                if "connector" not in entry:
                    errors.append(f"{path.name}: flow[{idx}] missing 'connector'")

    if FACADE_CONFIG_DIR.exists():
        for path in sorted(FACADE_CONFIG_DIR.glob("*.yaml")):
            try:
                yaml.safe_load(path.read_text())
            except yaml.YAMLError as exc:
                errors.append(f"functions/facade/config/{path.name}: invalid YAML - {exc}")

    if errors:
        print("Config validation failures:")
        for error in errors:
            print(f"  - {error}")
        return 1

    print("All config files pass validation.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
