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
        private const float ProfileRoadHeight = 0.06f; // un poco sobre las calles sin sección (0,05) para no parpadear donde se cruzan

        // Cada cuántos metros se corta una pieza de la sección contra las paredes de los edificios, y cada cuántos se revisa
        // si una vía de OpenStreetMap cae dentro de la sección de una calle corregida.
        private const float ProfileSampleSpacing = 1.5f;
        private const float ZoneSampleSpacing = 1f;
        private const float ZoneMargin = 0.5f;

        // En las calles sin recorte, la acera llega hasta la pared más retirada de la cuadra: se busca a esta distancia, a cada
        // lado de cada punto, a lo largo de la calle (una cuadra del centro mide unos 100 m).
        private const float ProfileBlockWindow = 60f;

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

        // Franja que ocupa la sección de una calle corregida: su eje y cuánto se abre de lado a lado.
        private sealed class StreetZone
        {
            public List<Vector2> Centerline;
            public float Low;
            public float High;
        }

        private static void BuildRoads(Transform parent, MapFile map)
        {
            var roadVertices = new List<Vector3>();
            var roadTriangles = new List<int>();
            var walkVertices = new List<Vector3>();
            var walkTriangles = new List<int>();

            List<StreetZone> zones = BuildStreetZones(map);
            int cutWays = 0;

            foreach (MapStreet street in map.calles)
            {
                // Las calles con sección propia se dibujan enteras en BuildStreetProfiles (calzada, aceras, ciclovía...).
                if (HasProfile(street))
                {
                    continue;
                }

                bool walkway = IsWalkwayType(street.tipo);
                List<Vector3> vertices = walkway ? walkVertices : roadVertices;
                List<int> triangles = walkway ? walkTriangles : roadTriangles;
                float y = walkway ? WalkwayHeight : RoadHeight;

                // Solo se recortan las líneas finas (cruces peatonales, aceras, ciclorrutas, escaleras); las calles se dejan enteras.
                if (zones.Count == 0 || !IsThinLineType(street.tipo))
                {
                    MapGeometry.AddRibbon(vertices, triangles, street.puntos, street.ancho, y);
                    continue;
                }

                // Lo que de esta línea caiga dentro de la sección de una calle corregida se quita: ahí la sección ya trae su
                // calzada, aceras y ciclovía, y la línea de OpenStreetMap (cruce peatonal, acera o ciclorruta) se vería encima.
                List<Vector2> dense = MapGeometry.Densify(street.puntos, ZoneSampleSpacing);
                var keep = new bool[dense.Count];
                bool anyRemoved = false;
                for (int i = 0; i < dense.Count; i++)
                {
                    keep[i] = !InsideAnyZone(zones, dense[i]);
                    anyRemoved |= !keep[i];
                }

                if (!anyRemoved)
                {
                    MapGeometry.AddRibbon(vertices, triangles, street.puntos, street.ancho, y);
                    continue;
                }

                cutWays++;
                int runStart = -1;
                for (int i = 0; i <= dense.Count; i++)
                {
                    bool kept = i < dense.Count && keep[i];
                    if (kept && runStart < 0)
                    {
                        runStart = i;
                    }
                    else if (!kept && runStart >= 0)
                    {
                        if (i - runStart >= 2)
                        {
                            MapGeometry.AddRibbon(vertices, triangles, MapGeometry.ToFlat(dense, runStart, i - runStart),
                                street.ancho, y);
                        }

                        runStart = -1;
                    }
                }
            }

            if (cutWays > 0)
            {
                Debug.Log("MapLoader: " + cutWays + " líneas de OpenStreetMap (cruces peatonales, aceras, ciclorrutas) " +
                          "se recortaron donde caen dentro de la sección de una calle corregida.");
            }

            CreateFlatObject(parent, "Calles", roadVertices, roadTriangles, new Color(0.20f, 0.20f, 0.22f));
            CreateFlatObject(parent, "Peatonal", walkVertices, walkTriangles, new Color(0.66f, 0.64f, 0.60f));
        }

        private static List<StreetZone> BuildStreetZones(MapFile map)
        {
            var zones = new List<StreetZone>();
            foreach (MapStreet street in map.calles)
            {
                if (!HasProfile(street))
                {
                    continue;
                }

                float low;
                float high;
                ProfileLateralExtent(street, out low, out high);
                zones.Add(new StreetZone
                {
                    Centerline = MapGeometry.Densify(street.puntos, ProfileSampleSpacing),
                    Low = low - ZoneMargin - street.perfil_extension_fachada,
                    High = high + ZoneMargin + street.perfil_extension_fachada,
                });
            }

            return zones;
        }

        private static bool InsideAnyZone(List<StreetZone> zones, Vector2 point)
        {
            foreach (StreetZone zone in zones)
            {
                if (MapGeometry.IsInsideStrip(zone.Centerline, point, zone.Low, zone.High))
                {
                    return true;
                }
            }

            return false;
        }

        // Cuánto se abre la sección de lado a lado desde el eje de la calle (positivo = izquierda), con el corrimiento aplicado.
        private static void ProfileLateralExtent(MapStreet street, out float low, out float high)
        {
            float total = 0f;
            float calzadaCenter = -1f;
            foreach (MapStreetPiece piece in street.perfil)
            {
                if (calzadaCenter < 0f && piece.tipo == CalzadaPiece)
                {
                    calzadaCenter = total + piece.ancho * 0.5f;
                }

                total += piece.ancho;
            }

            float reference = calzadaCenter >= 0f ? calzadaCenter : total * 0.5f;
            float direction = ProfileDirection(street);
            float a = (0f - reference + street.perfil_desplazamiento) * direction;
            float b = (total - reference + street.perfil_desplazamiento) * direction;
            low = Mathf.Min(a, b);
            high = Mathf.Max(a, b);
        }

        private static bool IsThinLineType(string streetType)
        {
            return streetType == "footway" || streetType == "cycleway" || streetType == "path" || streetType == "steps";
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

        // Dibuja la sección de las calles corregidas a mano: calzada, aceras, bordillos, plantas, ciclovía, piso peatonal.
        // Cada pieza se corta contra las paredes de los edificios (nada se mete dentro de una estructura) y las piezas de los
        // extremos de la sección se estiran hasta tocar la pared, si queda cerca (extender_hasta_fachadas_m).
        // Las piezas con altura llevan collider: el jugador sube a la acera como en la calle real.
        private static void BuildStreetProfiles(Transform parent, MapFile map)
        {
            var solidVertices = new Dictionary<string, List<Vector3>>();
            var solidTriangles = new Dictionary<string, List<int>>();
            var roadVertices = new List<Vector3>();
            var roadTriangles = new List<int>();
            var buildings = new BuildingIndex(map);
            int streetsDrawn = 0;
            int clippedPieces = 0;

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
                float shift = street.perfil_desplazamiento;
                float extension = street.perfil_extension_fachada;
                bool noClip = street.perfil_sin_recorte;

                List<Vector2> points = MapGeometry.Densify(street.puntos, ProfileSampleSpacing);
                if (points.Count < 2)
                {
                    continue;
                }

                var frame = new StripFrame(points);
                float reach = total * 0.5f + Mathf.Abs(shift) + extension + 1f;

                // Distancia del eje a la pared más cercana a cada lado, en cada punto.
                var wallLeft = new float[points.Count];
                var wallRight = new float[points.Count];
                for (int i = 0; i < points.Count; i++)
                {
                    if (buildings.IsInside(points[i]))
                    {
                        // El eje de la vía pasa por dentro de un contorno (dato raro): no se recorta ahí.
                        wallLeft[i] = reach;
                        wallRight[i] = reach;
                    }
                    else
                    {
                        wallLeft[i] = buildings.DistanceToWall(points[i], frame.Normals[i], reach);
                        wallRight[i] = buildings.DistanceToWall(points[i], -frame.Normals[i], reach);
                    }
                }

                // Sin recorte: la pared que cuenta en cada punto es la más retirada de la cuadra (de las que hay a la vista), no la
                // de ese punto. Así una estructura que sobresale no angosta la acera: el piso peatonal pasa por debajo de ella.
                float[] blockLeft = wallLeft;
                float[] blockRight = wallRight;
                if (noClip)
                {
                    int span = Mathf.CeilToInt(ProfileBlockWindow / ProfileSampleSpacing);
                    blockLeft = FarthestWallInWindow(wallLeft, reach, span);
                    blockRight = FarthestWallInWindow(wallRight, reach, span);
                }

                streetsDrawn++;
                int pieceCount = street.perfil.Length;
                for (int j = 0; j < pieceCount; j++)
                {
                    MapStreetPiece piece = street.perfil[j];
                    if (piece.ancho <= 0f)
                    {
                        continue;
                    }

                    bool isRoad = piece.tipo == CalzadaPiece;
                    float offset = (centers[j] - reference + shift) * direction;
                    float half = piece.ancho * 0.5f;

                    // Lado de la pieza que da al borde de la sección (hacia los edificios): ahí se estira hasta la pared.
                    bool firstPiece = j == 0;
                    bool lastPiece = j == pieceCount - 1;
                    bool stretchLow = extension > 0f && ((firstPiece && direction > 0f) || (lastPiece && direction < 0f));
                    bool stretchHigh = extension > 0f && ((firstPiece && direction < 0f) || (lastPiece && direction > 0f));

                    var low = new float[points.Count];
                    var high = new float[points.Count];
                    bool clipped = false;
                    for (int i = 0; i < points.Count; i++)
                    {
                        float lo = offset - half;
                        float hi = offset + half;
                        // Sin recorte, la pieza solo se estira hacia afuera (rellena el hueco hasta la pared) y nunca se acorta.
                        if (stretchHigh && blockLeft[i] <= hi + extension && (!noClip || blockLeft[i] > hi))
                        {
                            hi = blockLeft[i];
                        }

                        if (stretchLow && blockRight[i] <= -lo + extension && (!noClip || blockRight[i] > -lo))
                        {
                            lo = -blockRight[i];
                        }

                        float clampedLo = lo;
                        float clampedHi = hi;
                        if (!noClip)
                        {
                            clampedLo = Mathf.Max(lo, -wallRight[i]);
                            clampedHi = Mathf.Min(hi, wallLeft[i]);
                            if (clampedHi < clampedLo)
                            {
                                clampedLo = Mathf.Clamp(offset, -wallRight[i], wallLeft[i]);
                                clampedHi = clampedLo;
                            }
                        }

                        clipped |= clampedLo > lo + 0.01f || clampedHi < hi - 0.01f;
                        low[i] = clampedLo;
                        high[i] = clampedHi;
                    }

                    if (clipped)
                    {
                        clippedPieces++;
                    }

                    if (isRoad)
                    {
                        MapGeometry.AddSlab(roadVertices, roadTriangles, points, frame, low, high, ProfileRoadHeight, ProfileRoadHeight);
                        continue;
                    }

                    if (!solidVertices.ContainsKey(piece.tipo))
                    {
                        solidVertices[piece.tipo] = new List<Vector3>();
                        solidTriangles[piece.tipo] = new List<int>();
                    }

                    float top = PieceTopHeight(piece.tipo);
                    float bottom = top > PlazaTopHeight ? 0f : top;
                    MapGeometry.AddSlab(solidVertices[piece.tipo], solidTriangles[piece.tipo], points, frame,
                        low, high, top, bottom);
                }
            }

            CreateFlatObject(parent, "Calzadas con sección", roadVertices, roadTriangles, new Color(0.20f, 0.20f, 0.22f));
            foreach (KeyValuePair<string, List<Vector3>> entry in solidVertices)
            {
                CreateSolidObject(parent, "Calle: " + entry.Key, entry.Value, solidTriangles[entry.Key],
                    PieceColor(entry.Key));
            }

            if (streetsDrawn > 0)
            {
                Debug.Log("MapLoader: sección dibujada en " + streetsDrawn + " calles; " + clippedPieces +
                          " piezas se recortaron o estiraron contra paredes de edificios.");
            }
        }

        // Para cada punto, la mayor distancia a una pared dentro de la ventana (span puntos a cada lado), ignorando los puntos
        // donde no hay pared a la vista (distancia = reach). Si en la ventana no hay ninguna pared, devuelve reach.
        private static float[] FarthestWallInWindow(float[] wall, float reach, int span)
        {
            var result = new float[wall.Length];
            for (int i = 0; i < wall.Length; i++)
            {
                float farthest = reach;
                bool found = false;
                int from = Mathf.Max(0, i - span);
                int to = Mathf.Min(wall.Length - 1, i + span);
                for (int j = from; j <= to; j++)
                {
                    if (wall[j] >= reach - 0.01f)
                    {
                        continue;
                    }

                    if (!found || wall[j] > farthest)
                    {
                        farthest = wall[j];
                        found = true;
                    }
                }

                result[i] = farthest;
            }

            return result;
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
                // Los edificios con frente detallado (Coltejer) se dibujan aparte; si sus datos no sirven, caen a la caja.
                if (building.frente != null && building.frente.columnas > 0 &&
                    MapFacadeBuilder.Build(root.transform,
                        (string.IsNullOrEmpty(building.nombre) ? building.tipo : building.nombre) + " [" + building.id + ", " +
                        building.altura_origen + "]", building))
                {
                    continue;
                }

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
