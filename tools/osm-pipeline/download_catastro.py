#!/usr/bin/env python3
"""Descarga del catastro de Medellin (construcciones con numero de pisos) para la misma zona del mapa.

Por que existe: en OpenStreetMap casi ningun edificio de la zona trae altura (solo 12 de 135) y es
probable que falten edificios. La Alcaldia publica en su servidor de mapas la capa "Construccion"
(poligonos de construccion de cada predio, con numero_pisos). Este script baja los poligonos del
mismo recuadro que download_osm.py, sin tocarlos, para compararlos despues con OpenStreetMap.

El recuadro se pide en celdas pequenas (por defecto 7 x 7, de unos 100 m): una consulta de los
700 m de golpe hizo que el servidor respondiera 503, mientras que consultas de una celda pequena
si responden. Las construcciones que cruzan dos celdas se descartan por repetidas.

Uso (desde la raiz del repositorio, DESPUES de download_osm.py):

    python tools/osm-pipeline/download_catastro.py --dry-run   # solo muestra las celdas
    python tools/osm-pipeline/download_catastro.py             # descarga

Escribe en data/catastro/raw/<zona>.catastro.json (GeoJSON, lon/lat) y <zona>.catastro.meta.json.
Esa carpeta esta en .gitignore A PROPOSITO: la licencia de esta capa NO esta verificada todavia
(la Alcaldia dice que GeoMedellin ofrece datos abiertos, pero no se confirmo la licencia de esta
capa en concreto). No se sube al repositorio hasta confirmarla.

Fuente: Subsecretaria de Catastro, Alcaldia de Medellin. Solo libreria estandar de Python 3.8+.
"""

import argparse
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

LAYER_URL = "https://www.medellin.gov.co/servidormapas/rest/services/mapas_nacionales/VC_Catastro/MapServer/2"
OUT_FIELDS = "objectid,id_construccion,cbml,numero_pisos,numero_sotanos,numero_semisotanos,numero_mezanines,tipo_construccion,area_construida"
USER_AGENT = "MedalloCity-osm-pipeline/0.1 (proyecto personal; github.com/JesusGeliz/medallo_city)"
CELLS_PER_SIDE = 7
REQUEST_TIMEOUT_SECONDS = 120
RETRIES = 3
RETRY_WAIT_SECONDS = 10
PAUSE_BETWEEN_CELLS_SECONDS = 0.5

REPO_ROOT = Path(__file__).resolve().parents[2]
OSM_RAW_FOLDER = REPO_ROOT / "data" / "osm" / "raw"
OUT_FOLDER = REPO_ROOT / "data" / "catastro" / "raw"


def read_bbox(zone):
    """Recuadro (sur, oeste, norte, este) guardado por download_osm.py, para usar EXACTAMENTE la misma zona."""
    meta_path = OSM_RAW_FOLDER / "{}.meta.json".format(zone)
    if not meta_path.exists():
        raise SystemExit("Falta {}. Corre primero download_osm.py.".format(meta_path))
    meta = json.loads(meta_path.read_text(encoding="utf-8"))
    return tuple(meta["recuadro_sur_oeste_norte_este"])


def split_cells(bbox, per_side):
    """Divide el recuadro en per_side x per_side celdas (sur, oeste, norte, este)."""
    south, west, north, east = bbox
    d_lat = (north - south) / per_side
    d_lon = (east - west) / per_side
    return [(south + i * d_lat, west + j * d_lon, south + (i + 1) * d_lat, west + (j + 1) * d_lon)
            for i in range(per_side) for j in range(per_side)]


def cell_parameters(cell):
    south, west, north, east = cell
    return {
        "where": "1=1",
        "geometry": "{:.6f},{:.6f},{:.6f},{:.6f}".format(west, south, east, north),  # xmin,ymin,xmax,ymax
        "geometryType": "esriGeometryEnvelope",
        "inSR": "4326",
        "outSR": "4326",
        "spatialRel": "esriSpatialRelIntersects",
        "outFields": OUT_FIELDS,
        "returnGeometry": "true",
        "f": "geojson",
    }


def fetch_cell(layer_url, parameters):
    body = urllib.parse.urlencode(parameters).encode("utf-8")
    last_error = None
    for attempt in range(1, RETRIES + 1):
        request = urllib.request.Request(layer_url + "/query", data=body, headers={"User-Agent": USER_AGENT})
        try:
            with urllib.request.urlopen(request, timeout=REQUEST_TIMEOUT_SECONDS) as response:
                data = json.loads(response.read().decode("utf-8"))
            if "error" in data:
                raise RuntimeError("el servidor respondio con un error: {}".format(data["error"]))
            return data
        except (urllib.error.URLError, TimeoutError, json.JSONDecodeError, RuntimeError) as error:
            last_error = error
            print("    fallo (intento {} de {}): {}".format(attempt, RETRIES, error))
            time.sleep(RETRY_WAIT_SECONDS)
    raise RuntimeError("No se pudo descargar la celda. Ultimo error: {}".format(last_error))


def feature_key(feature):
    """Identificador para descartar repetidos: id_construccion, luego objectid, luego el id del feature."""
    properties = feature.get("properties", {})
    return properties.get("id_construccion") or properties.get("objectid") or feature.get("id")


def main():
    parser = argparse.ArgumentParser(description="Descarga construcciones del catastro de Medellin.")
    parser.add_argument("--name", default="coltejer", help="nombre de la zona (la misma de download_osm.py)")
    parser.add_argument("--cells", type=int, default=CELLS_PER_SIDE, help="celdas por lado (por defecto 7)")
    parser.add_argument("--url", default=LAYER_URL, help="URL de la capa (solo para pruebas)")
    parser.add_argument("--dry-run", action="store_true", help="solo muestra las celdas, sin descargar")
    args = parser.parse_args()

    bbox = read_bbox(args.name)
    cells = split_cells(bbox, args.cells)
    print("Zona: {}".format(args.name))
    print("Recuadro (sur, oeste, norte, este): {}".format(", ".join("{:.6f}".format(v) for v in bbox)))
    print("Capa: {}".format(args.url))
    print("Celdas: {} ({} por lado)".format(len(cells), args.cells))

    if args.dry_run:
        print("\nParametros de la primera celda:")
        for key, value in cell_parameters(cells[0]).items():
            print("  {} = {}".format(key, value))
        return 0

    found, repeated, truncated = {}, 0, []
    for number, cell in enumerate(cells, start=1):
        data = fetch_cell(args.url, cell_parameters(cell))
        batch = data.get("features", [])
        new = 0
        for feature in batch:
            key = feature_key(feature)
            if key in found:
                repeated += 1
            else:
                found[key] = feature
                new += 1
        print("Celda {:2d} de {}: {} construcciones ({} nuevas)".format(number, len(cells), len(batch), new))
        if data.get("exceededTransferLimit"):
            truncated.append(number)
        time.sleep(PAUSE_BETWEEN_CELLS_SECONDS)

    if truncated:
        print("AVISO: en las celdas {} el servidor dijo que hay mas construcciones de las que devolvio. "
              "Prueba con --cells {}.".format(truncated, args.cells * 2))

    features = list(found.values())
    if not features:
        print("Error: no llego ninguna construccion. No se guarda nada.")
        return 1

    with_floors = sum(1 for f in features if f.get("properties", {}).get("numero_pisos"))
    print("\nTotal: {} construcciones distintas ({} repetidas descartadas)".format(len(features), repeated))
    print("Con numero de pisos: {} de {}".format(with_floors, len(features)))

    OUT_FOLDER.mkdir(parents=True, exist_ok=True)
    data_path = OUT_FOLDER / "{}.catastro.json".format(args.name)
    meta_path = OUT_FOLDER / "{}.catastro.meta.json".format(args.name)
    data_path.write_text(json.dumps({"type": "FeatureCollection", "features": features}, ensure_ascii=False),
                         encoding="utf-8")
    meta_path.write_text(json.dumps({
        "zona": args.name,
        "descargado_utc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "capa": args.url,
        "recuadro_sur_oeste_norte_este": list(bbox),
        "celdas_por_lado": args.cells,
        "celdas_truncadas": truncated,
        "construcciones": len(features),
        "con_numero_pisos": with_floors,
        "fuente": "Subsecretaria de Catastro, Alcaldia de Medellin",
        "licencia": "NO VERIFICADA: no subir al repositorio hasta confirmarla (ver docstring).",
    }, ensure_ascii=False, indent=2), encoding="utf-8")

    print("\nListo.")
    print("  Datos:     {} ({:.0f} KB)".format(data_path.relative_to(REPO_ROOT), data_path.stat().st_size / 1024))
    print("  Metadatos: {}".format(meta_path.relative_to(REPO_ROOT)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
