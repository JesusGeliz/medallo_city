#!/usr/bin/env python3
"""Descarga de OpenStreetMap para una zona de Medallo City (paso 1 del pipeline).

Baja de la API Overpass las calles, los edificios, el tranvia y los parques de un
recuadro alrededor de un punto central, y los guarda tal cual en data/osm/raw/.
No transforma nada: eso lo hace el paso siguiente del pipeline.

Uso (desde la raiz del repositorio):

    python tools/osm-pipeline/download_osm.py                 # zona por defecto: Coltejer
    python tools/osm-pipeline/download_osm.py --dry-run       # solo muestra el recuadro y la consulta
    python tools/osm-pipeline/download_osm.py --half-size 500 # recuadro mas grande (metros desde el centro)

Solo usa la libreria estandar de Python 3.8 o mas nueva: no hay nada que instalar.

Datos de mapa: (c) colaboradores de OpenStreetMap, licencia ODbL.
Ver ATTRIBUTION.md en la raiz del repositorio.
"""

import argparse
import json
import math
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

# --- Zona por defecto: edificio Coltejer, centro de Medellin ---------------------------------
# Coordenadas de Wikipedia (6 15' 00" N, 75 33' 58" O), redondeadas al segundo de arco: pueden
# estar corridas unas decenas de metros. El script busca el Coltejer en OpenStreetMap y muestra
# su posicion real para que el centro se pueda corregir (ver docs/decisions/0002-zona-inicial.md).
ZONE_NAME = "coltejer"
CENTER_LAT = 6.25000
CENTER_LON = -75.56611

# Medio lado del recuadro, en metros. 350 m ~ 3 cuadras hacia cada lado, suponiendo cuadras de
# unos 100 m: ESA MEDIDA ES UNA ESTIMACION, se comprueba con los datos descargados.
HALF_SIZE_METERS = 350.0

METERS_PER_DEGREE_LAT = 111_320.0

OVERPASS_SERVERS = [
    "https://overpass-api.de/api/interpreter",
    "https://overpass.kumi.systems/api/interpreter",
]
USER_AGENT = "MedalloCity-osm-pipeline/0.1 (proyecto personal; github.com/JesusGeliz/medallo_city)"
REQUEST_TIMEOUT_SECONDS = 120
RETRIES_PER_SERVER = 2
RETRY_WAIT_SECONDS = 10

REPO_ROOT = Path(__file__).resolve().parents[2]
RAW_FOLDER = REPO_ROOT / "data" / "osm" / "raw"


def bounding_box(lat, lon, half_size_m):
    """Recuadro (sur, oeste, norte, este) de medio lado half_size_m alrededor de un punto."""
    d_lat = half_size_m / METERS_PER_DEGREE_LAT
    d_lon = half_size_m / (METERS_PER_DEGREE_LAT * math.cos(math.radians(lat)))
    return (lat - d_lat, lon - d_lon, lat + d_lat, lon + d_lon)


def format_bbox(bbox):
    return ",".join("{:.6f}".format(v) for v in bbox)


def zone_query(bbox):
    """Consulta Overpass: calles, edificios, tranvia/ferrocarril y parques del recuadro."""
    box = format_bbox(bbox)
    return (
        "[out:json][timeout:90];\n"
        "(\n"
        '  way["highway"]({b});\n'
        '  way["building"]({b});\n'
        '  relation["building"]({b});\n'
        '  way["railway"]({b});\n'
        '  way["leisure"]({b});\n'
        ");\n"
        "out geom;\n"
    ).format(b=box)


def landmark_query(lat, lon):
    """Busca el Coltejer en OpenStreetMap a menos de 400 m del centro."""
    return (
        "[out:json][timeout:30];\n"
        'nwr["name"~"Coltejer",i](around:400,{lat:.6f},{lon:.6f});\n'
        "out center tags;\n"
    ).format(lat=lat, lon=lon)


def run_overpass(query):
    """Envia la consulta, probando cada servidor y reintentando si esta ocupado."""
    body = urllib.parse.urlencode({"data": query}).encode("utf-8")
    last_error = None
    for server in OVERPASS_SERVERS:
        for attempt in range(1, RETRIES_PER_SERVER + 1):
            request = urllib.request.Request(
                server, data=body, headers={"User-Agent": USER_AGENT}
            )
            try:
                print("  consultando {} (intento {})...".format(server, attempt))
                with urllib.request.urlopen(request, timeout=REQUEST_TIMEOUT_SECONDS) as response:
                    return json.loads(response.read().decode("utf-8"))
            except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
                last_error = error
                print("  fallo: {}".format(error))
                time.sleep(RETRY_WAIT_SECONDS)
    raise RuntimeError("Ningun servidor Overpass respondio. Ultimo error: {}".format(last_error))


def count_by_kind(elements):
    counts = {"calles": 0, "edificios": 0, "ferrocarril_tranvia": 0, "parques": 0, "otros": 0}
    for element in elements:
        tags = element.get("tags", {})
        if "building" in tags:
            counts["edificios"] += 1
        elif "highway" in tags:
            counts["calles"] += 1
        elif "railway" in tags:
            counts["ferrocarril_tranvia"] += 1
        elif "leisure" in tags:
            counts["parques"] += 1
        else:
            counts["otros"] += 1
    return counts


def main():
    parser = argparse.ArgumentParser(description="Descarga datos de OpenStreetMap de una zona.")
    parser.add_argument("--name", default=ZONE_NAME, help="nombre de la zona (nombre de los archivos)")
    parser.add_argument("--lat", type=float, default=CENTER_LAT, help="latitud del centro")
    parser.add_argument("--lon", type=float, default=CENTER_LON, help="longitud del centro")
    parser.add_argument("--half-size", type=float, default=HALF_SIZE_METERS,
                        help="medio lado del recuadro en metros")
    parser.add_argument("--dry-run", action="store_true",
                        help="solo muestra el recuadro y la consulta, sin descargar")
    args = parser.parse_args()

    bbox = bounding_box(args.lat, args.lon, args.half_size)
    query = zone_query(bbox)

    print("Zona: {}".format(args.name))
    print("Centro: {:.5f}, {:.5f}".format(args.lat, args.lon))
    print("Recuadro (sur, oeste, norte, este): {}".format(format_bbox(bbox)))
    print("Tamano: {:.0f} m x {:.0f} m".format(args.half_size * 2, args.half_size * 2))

    if args.dry_run:
        print("\nConsulta que se enviaria:\n")
        print(query)
        return 0

    print("\n1) Buscando el Coltejer en OpenStreetMap para comprobar el centro...")
    try:
        landmark = run_overpass(landmark_query(args.lat, args.lon))
    except RuntimeError as error:
        print("   No se pudo comprobar el centro ({}). Se sigue igual.".format(error))
        landmark = {"elements": []}
    for element in landmark.get("elements", []):
        center = element.get("center") or element
        print("   Encontrado: {} (id {}) en {:.6f}, {:.6f}".format(
            element.get("tags", {}).get("name", "?"), element.get("id"),
            center.get("lat", float("nan")), center.get("lon", float("nan"))))
    if not landmark.get("elements"):
        print("   No se encontro ningun elemento llamado Coltejer cerca del centro.")

    print("\n2) Descargando calles, edificios, tranvia y parques...")
    data = run_overpass(query)
    elements = data.get("elements", [])
    counts = count_by_kind(elements)
    print("   Elementos: {} en total {}".format(len(elements), counts))
    if not elements:
        print("Error: la respuesta no trae elementos. No se guarda nada.")
        return 1

    RAW_FOLDER.mkdir(parents=True, exist_ok=True)
    data_path = RAW_FOLDER / "{}.json".format(args.name)
    meta_path = RAW_FOLDER / "{}.meta.json".format(args.name)

    data_path.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    metadata = {
        "zona": args.name,
        "descargado_utc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "centro": {"lat": args.lat, "lon": args.lon},
        "medio_lado_m": args.half_size,
        "recuadro_sur_oeste_norte_este": list(bbox),
        "elementos": counts,
        "consulta_overpass": query,
        "osm_base_timestamp": data.get("osm3s", {}).get("timestamp_osm_base"),
        "licencia": "Datos (c) colaboradores de OpenStreetMap, ODbL. Ver ATTRIBUTION.md.",
    }
    meta_path.write_text(json.dumps(metadata, ensure_ascii=False, indent=2), encoding="utf-8")

    size_kb = data_path.stat().st_size / 1024
    print("\nListo.")
    print("  Datos:     {} ({:.0f} KB)".format(data_path.relative_to(REPO_ROOT), size_kb))
    print("  Metadatos: {}".format(meta_path.relative_to(REPO_ROOT)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
