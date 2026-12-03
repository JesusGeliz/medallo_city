using System;
using UnityEngine;

namespace MedalloCity.Map
{
    // Estas clases reflejan EXACTAMENTE el archivo Assets/Map/<zona>.map.json que escribe
    // tools/osm-pipeline/transform_osm.py. JsonUtility lee por nombre de campo, por eso los
    // nombres van en español y con guion bajo, igual que en el JSON. No renombrar uno sin
    // renombrar el otro.
    //
    // Los puntos y anillos son listas planas: x0, z0, x1, z1, ... (metros desde el centro de la zona).
    // x = este, z = norte. Los anillos de edificios y parques van en sentido antihorario visto desde arriba.

    [Serializable]
    public class MapOrigin
    {
        public double lat;
        public double lon;
    }

    // Una pieza de la sección de una calle (acera, bordillo, plantas, calzada, ciclovía...).
    // Solo las calles corregidas a mano (data/osm/overrides) traen perfil.
    [Serializable]
    public class MapStreetPiece
    {
        public string tipo;
        public float ancho;
    }

    [Serializable]
    public class MapStreet
    {
        public long id;
        public string nombre;
        public string tipo;
        public float ancho;
        public string ancho_origen;
        public bool sentido_unico;
        public float[] puntos;

        // Sección de la calle de un lado a otro, empezando por el lado de la manzana. Puede venir vacía o nula.
        public MapStreetPiece[] perfil;

        // De qué lado de la vía (mirando en el sentido de "puntos") queda la primera pieza: "derecha" o "izquierda".
        public string perfil_lado_inicio;

        // Metros que se corre toda la sección (calzada incluida) respecto al eje de la vía, hacia el lado de la última pieza.
        public float perfil_desplazamiento;

        // Si es mayor que 0, el piso peatonal de la sección se extiende hasta tocar la pared de los edificios de cada lado,
        // siempre que la pared quede a menos de estos metros de su borde.
        public float perfil_extension_fachada;

        // Si es true, las piezas conservan su ancho aunque un edificio sobresalga: no se recortan contra las paredes
        // (solo se estiran hacia afuera para rellenar los huecos hasta la pared).
        public bool perfil_sin_recorte;
    }

    // Detalle del frente de un edificio (hoy solo el Coltejer): lo escribe tools/osm-pipeline/detallar_edificios.py y lo dibuja
    // MapFacadeBuilder. Los edificios sin detalle no traen este campo (queda nulo).
    [Serializable]
    public class MapFacade
    {
        public int indice_arista;      // cuál arista del anillo es el frente (de anillo[2*i] a anillo[2*(i+1)])
        public float retranqueo_m;     // cuánto se mete el frente hacia adentro entre el piso y alto_curva_m
        public float alto_curva_m;     // altura de esa curva
        public float alto_madera_m;    // altura de la franja de madera oscura del primer piso
        public int columnas;           // cantidad de columnas de concreto en el frente
        public float columna_ancho_m;
        public float columna_fondo_m;  // cuánto sobresalen las columnas del muro de vidrio
    }

    [Serializable]
    public class MapBuilding
    {
        public long id;
        public string nombre;
        public string tipo;
        public float altura;
        public string altura_origen; // "osm", "pisos", "catastro", "conocida" o "estimada" (esta última NO es un dato real)
        public float[] anillo;
        public MapFacade frente;
    }

    [Serializable]
    public class MapTram
    {
        public long id;
        public string nombre;
        public string tipo;
        public float[] puntos;
    }

    [Serializable]
    public class MapPark
    {
        public long id;
        public string nombre;
        public string tipo;
        public float[] anillo;
    }

    [Serializable]
    public class MapFile
    {
        public string zona;
        public MapOrigin origen;
        public float medio_lado_m;
        public string fuente;
        public MapStreet[] calles;
        public MapBuilding[] edificios;
        public MapTram[] tranvia;
        public MapPark[] parques;
    }
}
