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
        /// Agrega una losa a lo largo de una calle: una cinta de ancho dado, corrida de lado respecto al eje
        /// (centerOffset, en metros; positivo = a la izquierda del sentido de los puntos), con la cara de arriba
        /// a la altura top y paredes laterales hasta bottom. Con top casi igual a bottom queda plana, sin paredes.
        /// Se usa para aceras, bordillos, franjas de plantas y ciclovías.
        /// </summary>
        public static void AddSlab(List<Vector3> vertices, List<int> triangles, float[] flatPoints,
            float centerOffset, float width, float top, float bottom)
        {
            List<Vector2> points = ToPoints(flatPoints, true);
            int count = points.Count;
            if (count < 2)
            {
                return;
            }

            float half = width * 0.5f;

            // Normal izquierda (en x,z) de cada segmento.
            var segmentNormals = new Vector2[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 d = (points[i + 1] - points[i]).normalized;
                segmentNormals[i] = new Vector2(-d.y, d.x);
            }

            var leftEdge = new Vector2[count];
            var rightEdge = new Vector2[count];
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

                leftEdge[i] = points[i] + normal * ((centerOffset + half) * scale);
                rightEdge[i] = points[i] + normal * ((centerOffset - half) * scale);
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

            AddSlabWall(vertices, triangles, leftEdge, top, bottom, true);
            AddSlabWall(vertices, triangles, rightEdge, top, bottom, false);
        }

        // Pared lateral de una losa. Los vértices van aparte de los de la cara de arriba para que cada cara
        // tenga su propia normal (arista dura).
        private static void AddSlabWall(List<Vector3> vertices, List<int> triangles, Vector2[] edge,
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

        private static bool IsInsidePolygon(List<Vector2> ring, Vector2 point)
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
        private static List<Vector2> ToPoints(float[] flat, bool removeDuplicates)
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
}
