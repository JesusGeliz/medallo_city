using System.Collections.Generic;
using UnityEngine;

namespace MedalloCity.Map
{
    /// <summary>
    /// Lee el mapa real (Assets/Map/&lt;zona&gt;.map.json, hecho por tools/osm-pipeline) y arma en la
    /// escena el suelo, las calles, el tranvía, los parques y los edificios como cajas con su contorno real.
    ///
    /// El mapa NO se guarda dentro de la escena: se construye al presionar Play (o con el menú del
    /// componente, "Construir mapa", para verlo en el editor). Así la escena queda liviana y siempre
    /// refleja el archivo de datos.
    ///
    /// Si existe el mapa mezclado con el catastro (Assets/Map/&lt;zona&gt;.catastro.map.json, hecho por
    /// merge_catastro.py; NO está en el repositorio), se usa ese; si no, el de solo OpenStreetMap.
    ///
    /// Origen de las alturas ("altura_origen"): osm, pisos y catastro vienen de datos (catastro y pisos =
    /// número de pisos x 3,5 m, una aproximación); conocida es una altura puesta a mano (Coltejer);
    /// "estimada" es inventada (ver tools/osm-pipeline/README.md) y por eso va en otro color.
    /// </summary>
    public class MapLoader : MonoBehaviour
    {
        private const string BuiltRootName = "Mapa construido";
        private const float GroundMargin = 80f;
        private const float UnityPlaneSize = 10f;

        // Alturas (y) de cada capa plana, para que no se "peleen" entre sí al dibujarse.
        private const float ParkHeight = 0.03f;
        private const float RoadHeight = 0.05f;
        private const float WalkwayHeight = 0.07f;
        private const float TramHeight = 0.09f;
        private const float TramWidth = 3f;

        // Alturas de las piezas de la sección de una calle (metros sobre el suelo). El bordillo real mide unos 12-15 cm.
        private const string CalzadaPiece = "calzada";
        private const float CurbTopHeight = 0.15f;
        private const float BikeLaneTopHeight = 0.10f; // la ciclovía queda "un poquito" más alta que la calle
        private const float PlazaTopHeight = 0.07f;

        [Tooltip("Archivo del mapa de OpenStreetMap: Assets/Map/coltejer.map.json")]
        [SerializeField] private TextAsset mapJson;

        [Tooltip("Opcional: mapa mezclado con el catastro (Assets/Map/coltejer.catastro.map.json). Si está, se usa este.")]
        [SerializeField] private TextAsset mapJsonWithCatastro;

        [Tooltip("Construir el mapa solo al presionar Play.")]
        [SerializeField] private bool buildOnAwake = true;

        private void Awake()
        {
            if (buildOnAwake && Application.isPlaying)
            {
                Build();
            }
        }

        [ContextMenu("Construir mapa")]
        public void Build()
        {
            TextAsset source = mapJsonWithCatastro != null ? mapJsonWithCatastro : mapJson;
            if (source == null)
            {
                Debug.LogError("MapLoader: falta el archivo del mapa (Assets/Map/coltejer.map.json).", this);
                return;
            }

            MapFile map = JsonUtility.FromJson<MapFile>(source.text);
            if (map == null || map.edificios == null || map.calles == null)
            {
                Debug.LogError("MapLoader: el archivo del mapa no se pudo leer.", this);
                return;
            }

            Clear();

            var root = new GameObject(BuiltRootName);
            root.transform.SetParent(transform, false);
            root.hideFlags = HideFlags.DontSaveInEditor;

            BuildGround(root.transform, map);
            BuildRoads(root.transform, map);
            BuildStreetProfiles(root.transform, map);
            BuildTram(root.transform, map);
            BuildParks(root.transform, map);
            BuildBuildings(root.transform, map);

            Debug.Log("MapLoader: mapa \"" + map.zona + "\" construido desde " + source.name + " (" + map.calles.Length + " calles, " +
                      map.edificios.Length + " edificios, " + map.tranvia.Length + " tramos de tranvía, " +
                      map.parques.Length + " parques).", this);
        }

        [ContextMenu("Borrar mapa construido")]
        public void Clear()
        {
            Transform existing = transform.Find(BuiltRootName);
            while (existing != null)
            {
                if (Application.isPlaying)
                {
                    existing.gameObject.SetActive(false);
                    Destroy(existing.gameObject);
                    existing.name = BuiltRootName + " (viejo)";
                }
                else
                {
                    DestroyImmediate(existing.gameObject);
                }

                existing = transform.Find(BuiltRootName);
            }
        }

        private static void BuildGround(Transform parent, MapFile map)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Suelo";
            ground.transform.SetParent(parent, false);
            float size = (map.medio_lado_m + GroundMargin) * 2f;
            ground.transform.localScale = new Vector3(size / UnityPlaneSize, 1f, size / UnityPlaneSize);
            ground.GetComponent<MeshRenderer>().sharedMaterial = MakeMaterial("Suelo", new Color(0.42f, 0.42f, 0.40f));
        }

        private static void BuildRoads(Transform parent, MapFile map)
        {
            var roadVertices = new List<Vector3>();
            var roadTriangles = new List<int>();
            var walkVertices = new List<Vector3>();
            var walkTriangles = new List<int>();

            foreach (MapStreet street in map.calles)
            {
                // Una calle con sección propia y sin calzada (la carrera 49 peatonal) se dibuja entera en BuildStreetProfiles.
                if (HasProfile(street) && !ProfileHasCalzada(street))
                {
                    continue;
                }

                // Una calle con sección puede tener la calzada corrida respecto al eje de OpenStreetMap: se dibuja como
                // una losa plana (sin paredes) con ese corrimiento.
                if (HasProfile(street) && ProfileHasCalzada(street) && !IsWalkwayType(street.tipo))
                {
                    MapGeometry.AddSlab(roadVertices, roadTriangles, street.puntos,
                        ProfileDirection(street) * street.perfil_desplazamiento, street.ancho, RoadHeight, RoadHeight);
                    continue;
                }

                if (IsWalkwayType(street.tipo))
                {
                    MapGeometry.AddRibbon(walkVertices, walkTriangles, street.puntos, street.ancho, WalkwayHeight);
                }
                else
                {
                    MapGeometry.AddRibbon(roadVertices, roadTriangles, street.puntos, street.ancho, RoadHeight);
                }
            }

            CreateFlatObject(parent, "Calles", roadVertices, roadTriangles, new Color(0.20f, 0.20f, 0.22f));
            CreateFlatObject(parent, "Peatonal", walkVertices, walkTriangles, new Color(0.66f, 0.64f, 0.60f));
        }

        private static bool IsWalkwayType(string streetType)
        {
            return streetType == "footway" || streetType == "pedestrian" ||
                   streetType == "steps" || streetType == "cycleway" || streetType == "path";
        }

        // +1 si la primera pieza está a la derecha del sentido de los puntos (las demás quedan hacia la izquierda), -1 si no.
        private static float ProfileDirection(MapStreet street)
        {
            return street.perfil_lado_inicio == "derecha" ? 1f : -1f;
        }

        private static bool HasProfile(MapStreet street)
        {
            return street.perfil != null && street.perfil.Length > 0;
        }

        private static bool ProfileHasCalzada(MapStreet street)
        {
            foreach (MapStreetPiece piece in street.perfil)
            {
                if (piece.tipo == CalzadaPiece)
                {
                    return true;
                }
            }

            return false;
        }

        // Dibuja las piezas de la sección de las calles corregidas a mano (aceras, bordillos, plantas, ciclovía).
        // La calzada no se dibuja aquí: es la cinta de BuildRoads, y el eje de la calle (OpenStreetMap) es su centro.
        // Cada pieza es una losa con altura y paredes, y lleva collider: el jugador sube a la acera como en la calle real.
        private static void BuildStreetProfiles(Transform parent, MapFile map)
        {
            var vertices = new Dictionary<string, List<Vector3>>();
            var triangles = new Dictionary<string, List<int>>();

            foreach (MapStreet street in map.calles)
            {
                if (!HasProfile(street))
                {
                    continue;
                }

                // Posición del centro de cada pieza medida desde el borde de la primera pieza.
                float total = 0f;
                float calzadaCenter = -1f;
                var centers = new float[street.perfil.Length];
                for (int i = 0; i < street.perfil.Length; i++)
                {
                    centers[i] = total + street.perfil[i].ancho * 0.5f;
                    if (calzadaCenter < 0f && street.perfil[i].tipo == CalzadaPiece)
                    {
                        calzadaCenter = centers[i];
                    }

                    total += street.perfil[i].ancho;
                }

                // El eje de la calle es el centro de la calzada; sin calzada, el centro de toda la sección.
                float reference = calzadaCenter >= 0f ? calzadaCenter : total * 0.5f;

                // Las piezas tempranas quedan a la derecha del eje si la primera pieza está a la derecha, y a la
                // izquierda si no. En el eje, positivo = izquierda del sentido de los puntos.
                float direction = ProfileDirection(street);

                for (int i = 0; i < street.perfil.Length; i++)
                {
                    MapStreetPiece piece = street.perfil[i];
                    if (piece.tipo == CalzadaPiece || piece.ancho <= 0f)
                    {
                        continue;
                    }

                    if (!vertices.ContainsKey(piece.tipo))
                    {
                        vertices[piece.tipo] = new List<Vector3>();
                        triangles[piece.tipo] = new List<int>();
                    }

                    float top = PieceTopHeight(piece.tipo);
                    float bottom = top > PlazaTopHeight ? 0f : top;
                    MapGeometry.AddSlab(vertices[piece.tipo], triangles[piece.tipo], street.puntos,
                        (centers[i] - reference + street.perfil_desplazamiento) * direction, piece.ancho, top, bottom);
                }
            }

            foreach (KeyValuePair<string, List<Vector3>> entry in vertices)
            {
                CreateSolidObject(parent, "Calle: " + entry.Key, entry.Value, triangles[entry.Key],
                    PieceColor(entry.Key));
            }
        }

        private static float PieceTopHeight(string pieceType)
        {
            return pieceType == "ciclovia" ? BikeLaneTopHeight
                : pieceType == "piso_peatonal" ? PlazaTopHeight
                : CurbTopHeight;
        }

        private static Color PieceColor(string pieceType)
        {
            switch (pieceType)
            {
                case "acera_caminar": return new Color(0.66f, 0.64f, 0.60f);
                case "acerita": return new Color(0.62f, 0.60f, 0.57f);
                case "zona_bancas_puestos": return new Color(0.55f, 0.50f, 0.44f);
                case "franja_plantas": return new Color(0.26f, 0.45f, 0.24f);
                case "bordillo": return new Color(0.78f, 0.78f, 0.76f);
                case "ciclovia": return new Color(0.58f, 0.30f, 0.27f);
                case "piso_peatonal": return new Color(0.66f, 0.64f, 0.60f);
                default: return new Color(0.60f, 0.60f, 0.60f);
            }
        }

        private static void BuildTram(Transform parent, MapFile map)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (MapTram tram in map.tranvia)
            {
                MapGeometry.AddRibbon(vertices, triangles, tram.puntos, TramWidth, TramHeight);
            }

            CreateFlatObject(parent, "Tranvia", vertices, triangles, new Color(0.15f, 0.35f, 0.70f));
        }

        private static void BuildParks(Transform parent, MapFile map)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (MapPark park in map.parques)
            {
                MapGeometry.AddFlatPolygon(vertices, triangles, park.anillo, ParkHeight);
            }

            CreateFlatObject(parent, "Parques", vertices, triangles, new Color(0.30f, 0.52f, 0.28f));
        }

        private static void BuildBuildings(Transform parent, MapFile map)
        {
            var root = new GameObject("Edificios");
            root.transform.SetParent(parent, false);

            Material estimated = MakeMaterial("Edificio (altura estimada)", new Color(0.74f, 0.74f, 0.76f));
            Material known = MakeMaterial("Edificio (altura de los datos: osm, pisos o catastro)", new Color(0.55f, 0.70f, 0.86f));
            Material landmark = MakeMaterial("Edificio (altura conocida)", new Color(0.92f, 0.58f, 0.30f));

            int skipped = 0;
            foreach (MapBuilding building in map.edificios)
            {
                Mesh mesh = MapGeometry.BuildBuildingMesh(building.anillo, building.altura);
                if (mesh == null)
                {
                    skipped++;
                    continue;
                }

                string label = string.IsNullOrEmpty(building.nombre) ? building.tipo : building.nombre;
                var go = new GameObject(label + " [" + building.id + ", " + building.altura_origen + "]");
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;

                Material material = building.altura_origen == "conocida" ? landmark
                    : building.altura_origen == "estimada" ? estimated : known;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
            }

            if (skipped > 0)
            {
                Debug.LogWarning("MapLoader: " + skipped + " edificios se omitieron por contorno inválido.");
            }
        }

        private static void CreateFlatObject(Transform parent, string objectName, List<Vector3> vertices,
            List<int> triangles, Color color)
        {
            if (vertices.Count == 0)
            {
                return;
            }

            var mesh = new Mesh { name = objectName };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MakeMaterial(objectName, color);
        }

        // Como CreateFlatObject, pero con collider (el jugador camina encima).
        private static void CreateSolidObject(Transform parent, string objectName, List<Vector3> vertices,
            List<int> triangles, Color color)
        {
            if (vertices.Count == 0)
            {
                return;
            }

            var mesh = new Mesh { name = objectName };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = MakeMaterial(objectName, color);
        }

        // El shader de URP no se puede asumir presente en todos los proyectos; si no está, se cae al estándar.
        private static Material MakeMaterial(string materialName, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            var material = new Material(shader) { name = materialName, color = color };
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            // Dibujar las dos caras: así un error de orientación de una cara no la vuelve invisible.
            if (material.HasProperty("_Cull"))
            {
                material.SetFloat("_Cull", 0f);
            }

            return material;
        }
    }
}
