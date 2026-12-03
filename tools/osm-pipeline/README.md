# Pipeline de OpenStreetMap

Convierte datos de OpenStreetMap en el mapa del juego. Se hace por pasos; cada uno se puede repetir con otra zona.

## Paso 1: descargar (`download_osm.py`)

Baja las calles, los edificios, el tranvía y los parques de un recuadro alrededor de un punto y los guarda sin tocar en `data/osm/raw/`.

Requisito: Python 3.8 o más nuevo. No hay que instalar nada más.

Desde la raíz del repositorio:

```
python tools/osm-pipeline/download_osm.py --dry-run
python tools/osm-pipeline/download_osm.py
```

El primero solo muestra el recuadro y la consulta. El segundo descarga y escribe dos archivos:
- `data/osm/raw/coltejer.json`: los datos de OpenStreetMap.
- `data/osm/raw/coltejer.meta.json`: fecha de la descarga, centro, recuadro, cantidad de elementos y la consulta usada.

Opciones: `--name` (nombre de la zona), `--lat` y `--lon` (centro), `--half-size` (medio lado del recuadro en metros; por defecto 350, unos 700 m × 700 m).

La zona por defecto y lo que falta confirmar de ella están en `docs/decisions/0002-zona-inicial.md`.

## Pasos siguientes (todavía no existen)

2. Leer el JSON y generar calles y volúmenes de edificios con medidas reales.
3. Importarlos a Unity como escena (reemplaza a la escena gris de prueba).

## Licencia de los datos

Datos © colaboradores de OpenStreetMap, bajo la ODbL. Ver `ATTRIBUTION.md`.
