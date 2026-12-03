# Pipeline de OpenStreetMap

Convierte datos de OpenStreetMap en el mapa del juego. Se hace por pasos; cada uno se puede repetir con otra zona.

Requisito: Python 3.8 o más nuevo. No hay que instalar nada más.

## Paso 1: descargar (`download_osm.py`)

Baja las calles, los edificios, el tranvía y los parques de un recuadro alrededor de un punto y los guarda sin tocar en `data/osm/raw/`.

Desde la raíz del repositorio:

```
python tools/osm-pipeline/download_osm.py --dry-run
python tools/osm-pipeline/download_osm.py
```

El primero solo muestra el recuadro y la consulta. El segundo descarga y escribe dos archivos:
- `data/osm/raw/coltejer.json`: los datos de OpenStreetMap.
- `data/osm/raw/coltejer.meta.json`: fecha de la descarga, centro, recuadro, cantidad de elementos y la consulta usada.

Opciones: `--name` (nombre de la zona), `--lat` y `--lon` (centro), `--half-size` (medio lado del recuadro en metros; por defecto 350, unos 700 m × 700 m).

Los servidores de Overpass fallan de vez en cuando (502, timeout); el script reintenta solo y prueba un segundo servidor.

La zona por defecto y lo que falta confirmar de ella están en `docs/decisions/0002-zona-inicial.md`.

## Paso 2: convertir a metros (`transform_osm.py`)

Lee los datos crudos del paso 1 y escribe `game/MedalloCity/Assets/Map/coltejer.map.json`, el archivo que lee Unity:

```
python tools/osm-pipeline/transform_osm.py
```

El mapa queda en metros desde el centro de la zona (x = este, z = norte) y conserva la orientación real de las calles. Trae calles con ancho, edificios con altura, tramos de tranvía y parques.

Qué es dato real y qué es estimación:
- **Altura de edificios.** Cada edificio dice su origen en `altura_origen`: `osm` (etiqueta height), `pisos` (pisos × 3,5 m), `conocida` (puesta a mano, con fuente) o `estimada`. En el Coltejer, de 135 edificios solo 12 traen pisos o altura; el resto queda como `estimada`, un valor inventado entre 9 y 18 m que **no es real**.
- **Ancho de calles.** Si OpenStreetMap no lo trae, se estima por tipo de vía y número de carriles (3,3 m por carril).
- El script avisa cuando una etiqueta no cuadra (por ejemplo, una altura que contradice los pisos).

## Paso 3: importar a Unity (todavía no existe)

Un script de editor que lea `*.map.json` y arme las calles y las cajas de los edificios, reemplazando a la escena gris de prueba.

## Licencia de los datos

Datos © colaboradores de OpenStreetMap, bajo la ODbL. Ver `ATTRIBUTION.md`.
