#!/usr/bin/env python3
"""Tracking sozlesmesi tek kaynakli uretici.

Kaynak: contracts/tracking/contract.json (TEK duzenlenebilir manifest).
Bu betik manifestten platform sabitlerini deterministik uretir ve surum
driftini yakalayan bir kapi saglar.

Kullanim:
  python3 scripts/generate-tracking-contract.py          # uret (write)
  python3 scripts/generate-tracking-contract.py --check   # drift kapisi (CI/test)

Kapi kurallari:
  * Uretilen dosyalar diskteki commitli icerikle ayrisiyorsa hata.
  * 'wireLayout' degisip protocolVersion artirilmamissa hata
    (surum artirimi unutulamaz). Surum ancak artarak degisebilir.

Davranis degistiren slice'lar (Unity BufferLayout.cs, OpenAPI, vektor yollari,
1/288 -> 2/254 gecisi) BU betige sonradan hedef olarak eklenir; Spec-011
T005 kapsaminda yalnizca atil Swift/web/Worker sabit dosyalari uretilir.
"""
from __future__ import annotations

import hashlib
import json
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
CONTRACT_PATH = REPO_ROOT / "contracts" / "tracking" / "contract.json"
LOCK_PATH = REPO_ROOT / "contracts" / "tracking" / ".contract-lock.json"
OPENAPI_PATH = REPO_ROOT / "services" / "pairing-api" / "public" / "openapi.yaml"

HEADER_LINES = [
    "GENERATED FILE - elle duzenleme.",
    "Kaynak: contracts/tracking/contract.json",
    "Yeniden uret: python3 scripts/generate-tracking-contract.py",
]


def load_contract() -> dict:
    with CONTRACT_PATH.open(encoding="utf-8") as fh:
        return json.load(fh)


def wire_layout_hash(contract: dict) -> str:
    canonical = json.dumps(contract["wireLayout"], sort_keys=True, separators=(",", ":"))
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()


def _swift_header() -> str:
    return "\n".join(f"// {line}" for line in HEADER_LINES)


def _js_header() -> str:
    return "\n".join(f"// {line}" for line in HEADER_LINES)


def render_swift(contract: dict) -> str:
    wl = contract["wireLayout"]
    lines = [
        _swift_header(),
        "import Foundation",
        "",
        "public enum TrackingProtocol {",
        f"    public static let protocolVersion = {contract['protocolVersion']}",
    ]
    if "trackingSchemaVersion" in contract:
        lines.append(f"    public static let trackingSchemaVersion = {contract['trackingSchemaVersion']}")
    lines += [
        f"    public static let bufferFloatCount = {wl['totalFloats']}",
        f"    public static let handLandmarkCount = {wl['handLandmarkCount']}",
        f"    public static let handLandmarkStride = {wl['handLandmarkStride']}",
    ]
    if "armLandmarkStride" in wl:
        lines.append(f"    public static let armLandmarkStride = {wl['armLandmarkStride']}")
    lines += ["}", ""]
    return "\n".join(lines)


def _js_body(contract: dict) -> str:
    wl = contract["wireLayout"]
    lines = [f"export const PROTOCOL_VERSION = {contract['protocolVersion']};"]
    if "trackingSchemaVersion" in contract:
        lines.append(f"export const TRACKING_SCHEMA_VERSION = {contract['trackingSchemaVersion']};")
    lines += [
        f"export const BUFFER_FLOAT_COUNT = {wl['totalFloats']};",
        f"export const HAND_LANDMARK_COUNT = {wl['handLandmarkCount']};",
        f"export const HAND_LANDMARK_STRIDE = {wl['handLandmarkStride']};",
    ]
    if "armLandmarkStride" in wl:
        lines.append(f"export const ARM_LANDMARK_STRIDE = {wl['armLandmarkStride']};")
    return "\n".join(lines) + "\n"


def render_js(contract: dict) -> str:
    return f"{_js_header()}\n{_js_body(contract)}"


def render_unity_buffer_layout(contract: dict) -> str:
    wl = contract["wireLayout"]
    hands = wl["hands"]
    header = "\n".join(f"// {line}" for line in HEADER_LINES)
    lines = [
        header,
        "public static class BufferLayout",
        "{",
        f"    public const int Size              = {wl['totalFloats']};",
        f"    public const int LeftHandTracked   = {hands['left']['tracked']};",
        f"    public const int LeftNormLm        = {hands['left']['normalizedLandmarks']};",
        f"    public const int LeftWorldLm       = {hands['left']['worldLandmarks']};",
        f"    public const int RightHandTracked  = {hands['right']['tracked']};",
        f"    public const int RightNormLm       = {hands['right']['normalizedLandmarks']};",
        f"    public const int RightWorldLm      = {hands['right']['worldLandmarks']};",
    ]
    if "arms" in wl:
        arms = wl["arms"]
        lines += [
            f"    public const int LeftArmTracked    = {arms['left']['tracked']};",
            f"    public const int LeftElbow         = {arms['left']['elbow']};",
            f"    public const int LeftPoseWrist     = {arms['left']['poseWrist']};",
            f"    public const int RightArmTracked   = {arms['right']['tracked']};",
            f"    public const int RightElbow        = {arms['right']['elbow']};",
            f"    public const int RightPoseWrist    = {arms['right']['poseWrist']};",
            f"    public const int ArmLandmarkStride = {wl['armLandmarkStride']};",
        ]
    lines += ["}", ""]
    return "\n".join(lines)


def targets(contract: dict) -> dict[Path, str]:
    return {
        REPO_ROOT / "apps" / "ios" / "Sources" / "InosenseCore" / "Tracking"
        / "TrackingProtocol.generated.swift": render_swift(contract),
        REPO_ROOT / "apps" / "web" / "src" / "tracking-protocol.generated.js": render_js(contract),
        REPO_ROOT / "services" / "pairing-api" / "src"
        / "tracking-protocol.generated.js": render_js(contract),
        REPO_ROOT / "apps" / "unity" / "Assets" / "_Inosense" / "Tracking" / "Data"
        / "BufferLayout.cs": render_unity_buffer_layout(contract),
    }


def _openapi_enum_line(contract: dict) -> str:
    return f"      enum: [{contract['protocolVersion']}]"


def patch_openapi(text: str, contract: dict) -> str:
    """ProtocolVersion semasinin enum satirini manifest surumune gore ayarla."""
    lines = text.splitlines(keepends=True)
    schema_idx = None
    for i, line in enumerate(lines):
        if line.rstrip("\n") == "    ProtocolVersion:":
            schema_idx = i
            break
    if schema_idx is None:
        raise ValueError("openapi.yaml icinde 'ProtocolVersion:' semasi bulunamadi")
    expected = _openapi_enum_line(contract)
    for j in range(schema_idx + 1, len(lines)):
        stripped = lines[j].lstrip(" ")
        indent = len(lines[j]) - len(stripped)
        if lines[j].strip() == "":
            continue
        if indent <= 4:  # sema blogu bitti
            break
        if stripped.startswith("enum:"):
            newline = "\n" if lines[j].endswith("\n") else ""
            lines[j] = expected + newline
            return "".join(lines)
    raise ValueError("ProtocolVersion semasi altinda 'enum:' satiri bulunamadi")


def render_lock(contract: dict) -> str:
    payload = {
        "protocolVersion": contract["protocolVersion"],
        "wireLayoutHash": wire_layout_hash(contract),
    }
    return json.dumps(payload, indent=2) + "\n"


def read_lock() -> dict | None:
    if not LOCK_PATH.exists():
        return None
    with LOCK_PATH.open(encoding="utf-8") as fh:
        return json.load(fh)


def guard_version_bump(contract: dict, lock: dict | None) -> list[str]:
    """wireLayout degisip surum artmamissa hata mesaji dondur."""
    if lock is None:
        return []
    errors: list[str] = []
    current_hash = wire_layout_hash(contract)
    if current_hash != lock.get("wireLayoutHash"):
        if contract["protocolVersion"] == lock.get("protocolVersion"):
            errors.append(
                "wireLayout degismis ama protocolVersion ayni "
                f"({contract['protocolVersion']}). Kirici degisiklik icin "
                "protocolVersion artirilmalidir."
            )
        elif contract["protocolVersion"] < lock.get("protocolVersion", 0):
            errors.append(
                "protocolVersion yalnizca artarak degisebilir "
                f"(kilit: {lock.get('protocolVersion')}, manifest: {contract['protocolVersion']})."
            )
    return errors


def run_check(contract: dict) -> int:
    errors: list[str] = []

    for path, expected in targets(contract).items():
        rel = path.relative_to(REPO_ROOT)
        if not path.exists():
            errors.append(f"Eksik uretilmis dosya: {rel} (generator'i calistir)")
            continue
        if path.read_text(encoding="utf-8") != expected:
            errors.append(f"Drift: {rel} manifest ile ayrisiyor (generator'i calistir)")

    # OpenAPI: yalnizca ProtocolVersion semasinin enum satiri tek kaynaga baglidir.
    openapi_rel = OPENAPI_PATH.relative_to(REPO_ROOT)
    try:
        openapi_text = OPENAPI_PATH.read_text(encoding="utf-8")
        if patch_openapi(openapi_text, contract) != openapi_text:
            errors.append(f"Drift: {openapi_rel} ProtocolVersion enum manifestle ayrisiyor (generator'i calistir)")
    except (OSError, ValueError) as exc:
        errors.append(f"{openapi_rel}: {exc}")

    lock = read_lock()
    if lock is None:
        errors.append("Eksik kilit: contracts/tracking/.contract-lock.json (generator'i calistir)")
    else:
        if render_lock(contract) != LOCK_PATH.read_text(encoding="utf-8"):
            errors.append("Kilit dosyasi manifest ile ayrisiyor (generator'i calistir)")
        errors.extend(guard_version_bump(contract, lock))

    if errors:
        print("Tracking sozlesme kontrolu BASARISIZ:", file=sys.stderr)
        for err in errors:
            print(f"  - {err}", file=sys.stderr)
        return 1
    print("Tracking sozlesme kontrolu gecti.")
    return 0


def run_write(contract: dict) -> int:
    lock = read_lock()
    # Yazim modunda da surum guvencesi: layout degisip surum artmadiysa yazma.
    guard_errors = guard_version_bump(contract, lock)
    if guard_errors:
        print("Uretim engellendi:", file=sys.stderr)
        for err in guard_errors:
            print(f"  - {err}", file=sys.stderr)
        return 1

    for path, content in targets(contract).items():
        path.write_text(content, encoding="utf-8")
        print(f"yazildi: {path.relative_to(REPO_ROOT)}")

    openapi_text = OPENAPI_PATH.read_text(encoding="utf-8")
    patched = patch_openapi(openapi_text, contract)
    if patched != openapi_text:
        OPENAPI_PATH.write_text(patched, encoding="utf-8")
        print(f"guncellendi: {OPENAPI_PATH.relative_to(REPO_ROOT)} (ProtocolVersion.enum)")

    LOCK_PATH.write_text(render_lock(contract), encoding="utf-8")
    print(f"yazildi: {LOCK_PATH.relative_to(REPO_ROOT)}")
    return 0


def main(argv: list[str]) -> int:
    check = "--check" in argv[1:]
    unknown = [a for a in argv[1:] if a != "--check"]
    if unknown:
        print(f"Bilinmeyen arguman: {unknown}", file=sys.stderr)
        return 2
    contract = load_contract()
    return run_check(contract) if check else run_write(contract)


if __name__ == "__main__":
    raise SystemExit(main(sys.argv))
