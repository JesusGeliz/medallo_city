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
    }

    [Serializable]
    public class MapBuilding
    {
        public long id;
        public string nombre;
        public string tipo;
        public float altura;
        public string altura_origen; // "osm", "pisos", "conocida" o "estimada" (esta última NO es un dato real)
        public float[] anillo;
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
