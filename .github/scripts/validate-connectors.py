#!/usr/bin/env python3
import sys
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent.parent.parent
FUNCTIONS_DIR = ROOT / "functions"

REQUIRED_TOP_KEYS = {"name", "version", "trigger", "requires"}

REQUIRED_FILES = [
    "README.md",
    "connector.yaml",
    "Program.cs",
    "host.json",
]


def check_directory(path: Path) -> bool:
    return path.is_dir() and any(path.iterdir())


def main() -> int:
    errors = []
    connectors = [d for d in sorted(FUNCTIONS_DIR.iterdir()) if d.is_dir()]

    for connector_dir in connectors:
        connector = connector_dir.name
        manifest = connector_dir / "connector.yaml"

        if not manifest.exists():
            errors.append(f"{connector}: missing connector.yaml")
            continue

        try:
            with manifest.open() as f:
                doc = yaml.safe_load(f) or {}
        except yaml.YAMLError as exc:
            errors.append(f"{connector}: invalid YAML in connector.yaml - {exc}")
            continue

        missing_keys = REQUIRED_TOP_KEYS - set(doc.keys())
        if missing_keys:
            errors.append(f"{connector}: connector.yaml missing {sorted(missing_keys)}")

        readme = connector_dir / "README.md"
        if not readme.exists():
            errors.append(f"{connector}: missing README.md")
        elif "Infrastructure required" not in readme.read_text():
            errors.append(f"{connector}: README missing 'Infrastructure required' section")

        for rel in REQUIRED_FILES:
            if not (connector_dir / rel).exists():
                errors.append(f"{connector}: missing {rel}")

        if not any(connector_dir.glob("*.csproj")):
            errors.append(f"{connector}: missing .csproj file")

        for subdir in ("Functions", "Options", "config", "infra", "tests"):
            if not check_directory(connector_dir / subdir):
                errors.append(f"{connector}: missing or empty {subdir}/")

        if not any((connector_dir / "config").glob("*.schema.json")):
            errors.append(f"{connector}: missing config/*.schema.json")

        if not any((connector_dir / "config").glob("*.sample.yaml")):
            errors.append(f"{connector}: missing config/*.sample.yaml")

    if errors:
        print("Connector contract failures:")
        for error in errors:
            print(f"  - {error}")
        return 1

    print(f"All {len(connectors)} connectors pass contract checks.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
