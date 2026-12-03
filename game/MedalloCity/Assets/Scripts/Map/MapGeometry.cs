using System.Collections.Generic;
using UnityEngine;

namespace MedalloCity.Map
{
    /// <summary>
    /// Geometría del mapa: cintas para las calles, prismas para los edificios y búsqueda de un
    /// punto de aparición libre. Todo en metros; x = este, z = norte, y = altura.
    /// Unity dibuja una cara solo si sus vértices se ven en sentido horario desde el lado visible.
    /// </summary>
    public static class MapGeometry
    {
        private const float CollinearEpsilon = 1e-5f;
        private const float InsideEpsilon = 1e-6f;
        private const float MaxMiterScale = 2f;
        private const float SpawnMinRoadWidth = 6f;
        private const float SlabMinWidth = 0.02f;

        /// <summary>
        /// Agrega a las listas una cinta plana (la calle) de ancho dado, a la altura y.
        /// Las uniones entre tramos se recortan con una "inglete" para que no queden huecos.
        /// </summary>
        public static void AddRibbon(List<Vector3> vertices, List<int> triangles, float[] flatPoints, float width, float y)
        {
            List<Vector2> points = ToPoints(flatPoints, true);
            int count = points.Count;
            if (count < 2)
            {
                return;
            }

            float half = width * 0.5f;
            int firstVertex = vertices.Count;

            // Normal izquierda (en x,z) de cada segmento.
            var segmentNormals = new Vector2[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 d = (points[i + 1] - points[i]).normalized;
                segmentNormals[i] = new Vector2(-d.y, d.x);
            }

            for (int i = 0; i < count; i++)
            {
                Vector2 normal;
                float scale = 1f;
                if (i == 0)
                {
                    normal = segmentNormals[0];
                }
                else if (i == count - 1)
                {
                    normal = segmentNormals[count - 2];
                }
                else
                {
                    Vector2 sum = segmentNormals[i - 1] + segmentNormals[i];
                    normal = sum.sqrMagnitude < 1e-6f ? segmentNormals[i] : sum.normalized;
                    float dot = Vector2.Dot(normal, segmentNormals[i]);
                    scale = Mathf.Min(MaxMiterScale, 1f / Mathf.Max(0.5f, dot));
                }

                Vector2 left = points[i] + normal * (half * scale);
                Vector2 right = points[i] - normal * (half * scale);
                vertices.Add(new Vector3(left.x, y, left.y));
                vertices.Add(new Vector3(right.x, y, right.y));
            }

            for (int i = 0; i < count - 1; i++)
            {
                int l0 = firstVertex + i * 2;
                int r0 = l0 + 1;
                int l1 = l0 + 2;
                int r1 = l0 + 3;
                triangles.Add(l0); triangles.Add(l1); triangles.Add(r1);
                triangles.Add(l0); triangles.Add(r1); triangles.Add(r0);
            }
        }

        /// <summary>
        /// Parte una polilínea en tramos de a lo sumo maxSpacing metros, para poder recortar las piezas de una calle
        /// contra las paredes de los edificios cada pocos metros.
        /// </summary>
        public static List<Vector2> Densify(float[] flatPoints, float maxSpacing)
        {
            List<Vector2> points = ToPoints(flatPoints, true);
            var result = new List<Vector2>();
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0)
                {
                    Vector2 a = points[i - 1];
                    Vector2 b = points[i];
                    int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / maxSpacing));
                    for (int k = 1; k < pieces; k++)
                    {
                        result.Add(Vector2.Lerp(a, b, (float)k / pieces));
                    }
                }

                result.Add(points[i]);
            }

            return result;
        }

        /// <summary>
        /// Agrega una losa a lo largo de una calle. En cada punto, la losa ocupa desde low[i] hasta high[i] metros
        /// medidos de lado desde el eje (positivo = a la izquierda del sentido de los puntos). La cara de arriba va a
        /// la altura top y las paredes laterales bajan hasta bottom; con top casi igual a bottom queda plana, sin paredes.
        /// Si high - low es casi 0 en un punto, la losa desaparece ahí (se usa para cortarla contra una pared).
        /// Se usa para aceras, bordillos, franjas de plantas, ciclovías, el piso peatonal y la calzada.
        /// </summary>
        public static void AddSlab(List<Vector3> vertices, List<int> triangles, List<Vector2> points, StripFrame frame,
            float[] low, float[] high, float top, float bottom)
        {
            int count = points.Count;
            if (count < 2)
            {
                return;
            }

            var leftEdge = new Vector2[count];
            var rightEdge = new Vector2[count];
            var present = new bool[count];
            for (int i = 0; i < count; i++)
            {
                present[i] = high[i] - low[i] >= SlabMinWidth;
                Vector2 normal = frame.Normals[i] * frame.Scales[i];
                leftEdge[i] = points[i] + normal * high[i];
                rightEdge[i] = points[i] + normal * low[i];
            }

            var active = new bool[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                active[i] = present[i] || present[i + 1];
            }

            // Cara de arriba (mismo orden de vértices que AddRibbon: se ve desde arriba).
            int firstVertex = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                vertices.Add(new Vector3(leftEdge[i].x, top, leftEdge[i].y));
                vertices.Add(new Vector3(rightEdge[i].x, top, rightEdge[i].y));
            }

            for (int i = 0; i < count - 1; i++)
            {
                if (!active[i])
                {
                    continue;
                }

                int l0 = firstVertex + i * 2;
                int r0 = l0 + 1;
                int l1 = l0 + 2;
                int r1 = l0 + 3;
                triangles.Add(l0); triangles.Add(l1); triangles.Add(r1);
                triangles.Add(l0); triangles.Add(r1); triangles.Add(r0);
            }

            if (top - bottom < 0.01f)
            {
                return;
            }

            AddSlabWall(vertices, triangles, leftEdge, active, top, bottom, true);
            AddSlabWall(vertices, triangles, rightEdge, active, top, bottom, false);
        }

        // Pared lateral de una losa. Los vértices van aparte de los de la cara de arriba para que cada cara
        // tenga su propia normal (arista dura). Solo se dibujan los tramos activos.
        private static void AddSlabWall(List<Vector3> vertices, List<int> triangles, Vector2[] edge, bool[] active,
            float top, float bottom, bool facesLeft)
        {
            int firstVertex = vertices.Count;
            for (int i = 0; i < edge.Length; i++)
            {
                vertices.Add(new Vector3(edge[i].x, top, edge[i].y));
                vertices.Add(new Vector3(edge[i].x, bottom, edge[i].y));
            }

            for (int i = 0; i < edge.Length - 1; i++)
            {
                if (!active[i])
                {
                    continue;
                }

                int t0 = firstVertex + i * 2;
                int b0 = t0 + 1;
                int t1 = t0 + 2;
                int b1 = t0 + 3;
                if (facesLeft)
                {
                    triangles.Add(t0); triangles.Add(b0); triangles.Add(b1);
                    triangles.Add(t0); triangles.Add(b1); triangles.Add(t1);
                }
                else
                {
                    triangles.Add(t0); triangles.Add(t1); triangles.Add(b1);
                    triangles.Add(t0); triangles.Add(b1); triangles.Add(b0);
                }
            }
        }

        /// <summary>
        /// Dice si un punto cae dentro de una franja a lo largo de una polilínea: entre lateralLow y lateralHigh metros de
        /// lado desde el eje (positivo = izquierda del sentido de los puntos), sin pasar de los extremos de la polilínea.
        /// </summary>
        public static bool IsInsideStrip(List<Vector2> centerline, Vector2 point, float lateralLow, float lateralHigh)
        {
            for (int i = 0; i + 1 < centerline.Count; i++)
            {
                Vector2 a = centerline[i];
                Vector2 d = centerline[i + 1] - a;
                float length = d.magnitude;
                if (length < 1e-4f)
                {
                    continue;
                }

                d /= length;
                Vector2 toPoint = point - a;
                float along = Vector2.Dot(toPoint, d);
                if (along < 0f || along > length)
                {
                    continue;
                }

                float lateral = toPoint.y * d.x - toPoint.x * d.y; // positivo a la izquierda de d
                if (lateral >= lateralLow && lateral <= lateralHigh)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Convierte count puntos, desde start, en la lista plana [x0, z0, x1, z1, ...].</summary>
        public static float[] ToFlat(List<Vector2> points, int start, int count)
        {
            var flat = new float[count * 2];
            for (int i = 0; i < count; i++)
            {
                flat[i * 2] = points[start + i].x;
                flat[i * 2 + 1] = points[start + i].y;
            }

            return flat;
        }

        /// <summary>Agrega un polígono plano (parque) mirando hacia arriba, a la altura y.</summary>
        public static void AddFlatPolygon(List<Vector3> vertices, List<int> triangles, float[] flatRing, float y)
        {
            List<Vector2> ring = ToPoints(flatRing, false);
            if (ring.Count < 3)
            {
                return;
            }

            int firstVertex = vertices.Count;
            foreach (Vector2 p in ring)
            {
                vertices.Add(new Vector3(p.x, y, p.y));
            }

            AddCap(triangles, ring, firstVertex);
        }

        /// <summary>
        /// Construye el prisma de un edificio: tapa de arriba y paredes. Devuelve null si el contorno no sirve.
        /// </summary>
        public static Mesh BuildBuildingMesh(float[] flatRing, float height)
        {
            List<Vector2> ring = ToPoints(flatRing, false);
            if (ring.Count < 3 || height <= 0f)
            {
                return null;
            }

            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            // Tapa: primero los vértices de arriba (0..n-1), luego los triángulos.
            foreach (Vector2 p in ring)
            {
                vertices.Add(new Vector3(p.x, height, p.y));
            }
            AddCap(triangles, ring, 0);

            // Paredes: 4 vértices por arista (así cada pared se ilumina plana).
            for (int i = 0; i < ring.Count; i++)
            {
                Vector2 a = ring[i];
                Vector2 b = ring[(i + 1) % ring.Count];
                int start = vertices.Count;
                vertices.Add(new Vector3(a.x, 0f, a.y));     // a abajo
                vertices.Add(new Vector3(a.x, height, a.y)); // a arriba
                vertices.Add(new Vector3(b.x, height, b.y)); // b arriba
                vertices.Add(new Vector3(b.x, 0f, b.y));     // b abajo
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            var mesh = new Mesh { name = "Edificio" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Busca un punto de aparición para el jugador: el vértice de calle (de las anchas, para
        /// vehículos) más cercano al punto de referencia que no quede dentro de ningún edificio.
        /// </summary>
        public static Vector2 FindSpawn(MapFile map, Vector2 reference)
        {
            Vector2 best = reference;
            float bestDistance = float.MaxValue;

            foreach (MapStreet street in map.calles)
            {
                if (street.ancho < SpawnMinRoadWidth || !IsDrivable(street.tipo))
                {
                    continue;
                }

                foreach (Vector2 p in ToPoints(street.puntos, false))
                {
                    float distance = (p - reference).sqrMagnitude;
                    if (distance >= bestDistance || IsInsideAnyBuilding(map, p))
                    {
                        continue;
                    }

                    bestDistance = distance;
                    best = p;
                }
            }

            return best;
        }

        /// <summary>Centro (promedio de vértices) del edificio con altura "conocida", o el origen si no hay.</summary>
        public static Vector2 FindLandmarkCenter(MapFile map)
        {
            foreach (MapBuilding building in map.edificios)
            {
                if (building.altura_origen == "conocida")
                {
                    List<Vector2> ring = ToPoints(building.anillo, false);
                    var sum = Vector2.zero;
                    foreach (Vector2 p in ring)
                    {
                        sum += p;
                    }
                    return ring.Count > 0 ? sum / ring.Count : Vector2.zero;
                }
            }

            return Vector2.zero;
        }

        private static bool IsDrivable(string type)
        {
            return type != "footway" && type != "pedestrian" && type != "steps" &&
                   type != "cycleway" && type != "busway" && type != "path";
        }

        private static bool IsInsideAnyBuilding(MapFile map, Vector2 point)
        {
            foreach (MapBuilding building in map.edificios)
            {
                if (IsInsidePolygon(ToPoints(building.anillo, false), point))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsInsidePolygon(List<Vector2> ring, Vector2 point)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                bool crosses = (ring[i].y > point.y) != (ring[j].y > point.y) &&
                               point.x < (ring[j].x - ring[i].x) * (point.y - ring[i].y) /
                               (ring[j].y - ring[i].y) + ring[i].x;
                if (crosses)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>Convierte [x0, z0, x1, z1, ...] en puntos; con removeDuplicates quita puntos repetidos seguidos.</summary>
        internal static List<Vector2> ToPoints(float[] flat, bool removeDuplicates)
        {
            var points = new List<Vector2>();
            if (flat == null)
            {
                return points;
            }

            for (int i = 0; i + 1 < flat.Length; i += 2)
            {
                var p = new Vector2(flat[i], flat[i + 1]);
                if (removeDuplicates && points.Count > 0 && (points[points.Count - 1] - p).sqrMagnitude < 1e-6f)
                {
                    continue;
                }
                points.Add(p);
            }

            return points;
        }

        /// <summary>
        /// Triangula un polígono simple (anillo antihorario en x,z) cortando "orejas" y agrega los
        /// triángulos en sentido horario visto desde arriba. Los vértices ya deben estar en la lista
        /// de vértices a partir de firstVertex, en el mismo orden que el anillo.
        /// </summary>
        private static void AddCap(List<int> triangles, List<Vector2> ring, int firstVertex)
        {
            var remaining = new List<int>();
            for (int i = 0; i < ring.Count; i++)
            {
                remaining.Add(i);
            }

            while (remaining.Count > 3)
            {
                bool cutEar = false;
                int n = remaining.Count;

                for (int i = 0; i < n; i++)
                {
                    int ia = remaining[(i + n - 1) % n];
                    int ib = remaining[i];
                    int ic = remaining[(i + 1) % n];
                    Vector2 a = ring[ia];
                    Vector2 b = ring[ib];
                    Vector2 c = ring[ic];

                    float cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                    if (Mathf.Abs(cross) < CollinearEpsilon)
                    {
                        // Vértice en línea recta: no aporta, se quita sin triángulo.
                        remaining.RemoveAt(i);
                        cutEar = true;
                        break;
                    }

                    if (cross < 0f || ContainsOtherVertex(ring, remaining, ia, ib, ic))
                    {
                        continue;
                    }

                    // Triángulo (a, b, c) es antihorario; Unity lo quiere horario: (a, c, b).
                    triangles.Add(firstVertex + ia);
                    triangles.Add(firstVertex + ic);
                    triangles.Add(firstVertex + ib);
                    remaining.RemoveAt(i);
                    cutEar = true;
                    break;
                }

                if (!cutEar)
                {
                    // Contorno raro (se cruza a sí mismo): abanico simple para no dejar un hueco.
                    for (int i = 1; i + 1 < remaining.Count; i++)
                    {
                        triangles.Add(firstVertex + remaining[0]);
                        triangles.Add(firstVertex + remaining[i + 1]);
                        triangles.Add(firstVertex + remaining[i]);
                    }
                    return;
                }
            }

            if (remaining.Count == 3)
            {
                triangles.Add(firstVertex + remaining[0]);
                triangles.Add(firstVertex + remaining[2]);
                triangles.Add(firstVertex + remaining[1]);
            }
        }

        private static bool ContainsOtherVertex(List<Vector2> ring, List<int> remaining, int ia, int ib, int ic)
        {
            Vector2 a = ring[ia];
            Vector2 b = ring[ib];
            Vector2 c = ring[ic];

            foreach (int k in remaining)
            {
                if (k == ia || k == ib || k == ic)
                {
                    continue;
                }

                Vector2 p = ring[k];
                if (Side(a, b, p) > InsideEpsilon && Side(b, c, p) > InsideEpsilon && Side(c, a, p) > InsideEpsilon)
                {
                    return true;
                }
            }

            return false;
        }

        private static float Side(Vector2 a, Vector2 b, Vector2 p)
        {
            return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        }
    }
    /// <summary>
    /// Normales laterales de una polilínea (con inglete en las uniones), para correr piezas de lado respecto al eje.
    /// Normals[i] es la normal izquierda (en x,z) y Scales[i] cuánto hay que alargar el corrimiento en una esquina.
    /// </summary>
    public sealed class StripFrame
    {
        private const float MaxMiterScale = 2f;

        public readonly Vector2[] Normals;
        public readonly float[] Scales;

        public StripFrame(List<Vector2> points)
        {
            int count = points.Count;
            Normals = new Vector2[count];
            Scales = new float[count];
            if (count < 2)
            {
                return;
            }

            var segmentNormals = new Vector2[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 d = (points[i + 1] - points[i]).normalized;
                segmentNormals[i] = new Vector2(-d.y, d.x);
            }

            for (int i = 0; i < count; i++)
            {
                if (i == 0)
                {
                    Normals[i] = segmentNormals[0];
                    Scales[i] = 1f;
                }
                else if (i == count - 1)
                {
                    Normals[i] = segmentNormals[count - 2];
                    Scales[i] = 1f;
                }
                else
                {
                    Vector2 sum = segmentNormals[i - 1] + segmentNormals[i];
                    Normals[i] = sum.sqrMagnitude < 1e-6f ? segmentNormals[i] : sum.normalized;
                    float dot = Vector2.Dot(Normals[i], segmentNormals[i]);
                    Scales[i] = Mathf.Min(MaxMiterScale, 1f / Mathf.Max(0.5f, dot));
                }
            }
        }
    }

    /// <summary>
    /// Contornos de todos los edificios del mapa, para preguntar a qué distancia queda la pared más cercana en una
    /// dirección. Se usa para que las calles, aceras y pisos peatonales lleguen hasta la pared y no se metan dentro.
    /// </summary>
    public sealed class BuildingIndex
    {
        private const float MinHitDistance = 0.01f;

        private readonly List<List<Vector2>> rings = new List<List<Vector2>>();
        private readonly List<Vector2> mins = new List<Vector2>();
        private readonly List<Vector2> maxs = new List<Vector2>();

        public BuildingIndex(MapFile map)
        {
            foreach (MapBuilding building in map.edificios)
            {
                List<Vector2> ring = MapGeometry.ToPoints(building.anillo, false);
                if (ring.Count < 3)
                {
                    continue;
                }

                Vector2 min = ring[0];
                Vector2 max = ring[0];
                foreach (Vector2 p in ring)
                {
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }

                rings.Add(ring);
                mins.Add(min);
                maxs.Add(max);
            }
        }

        public bool IsInside(Vector2 point)
        {
            for (int r = 0; r < rings.Count; r++)
            {
                if (point.x < mins[r].x || point.x > maxs[r].x || point.y < mins[r].y || point.y > maxs[r].y)
                {
                    continue;
                }

                if (MapGeometry.IsInsidePolygon(rings[r], point))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Distancia desde origin, en la dirección unitaria direction, hasta la primera pared de un edificio;
        /// devuelve maxDistance si no hay ninguna más cerca. origin debe estar fuera de los edificios.
        /// </summary>
        public float DistanceToWall(Vector2 origin, Vector2 direction, float maxDistance)
        {
            Vector2 end = origin + direction * maxDistance;
            Vector2 boxMin = Vector2.Min(origin, end);
            Vector2 boxMax = Vector2.Max(origin, end);
            float best = maxDistance;

            for (int r = 0; r < rings.Count; r++)
            {
                if (maxs[r].x < boxMin.x || mins[r].x > boxMax.x || maxs[r].y < boxMin.y || mins[r].y > boxMax.y)
                {
                    continue;
                }

                List<Vector2> ring = rings[r];
                for (int i = 0; i < ring.Count; i++)
                {
                    Vector2 a = ring[i];
                    Vector2 edge = ring[(i + 1) % ring.Count] - a;
                    float den = direction.x * edge.y - direction.y * edge.x;
                    if (Mathf.Abs(den) < 1e-9f)
                    {
                        continue;
                    }

                    Vector2 toStart = a - origin;
                    float t = (toStart.x * edge.y - toStart.y * edge.x) / den;
                    float u = (toStart.x * direction.y - toStart.y * direction.x) / den;
                    if (u < 0f || u > 1f || t < MinHitDistance || t >= best)
                    {
                        continue;
                    }

                    best = t;
                }
            }

            return best;
        }
    }
}
