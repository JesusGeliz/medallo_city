using System.Collections.Generic;
using UnityEngine;

namespace MedalloCity.Map
{
    /// <summary>
    /// Dibuja un edificio con el frente detallado (hoy: el Edificio Coltejer). El contorno del edificio se extruye como siempre,
    /// pero el frente (la arista que mira a la calle) cambia así:
    ///   - Entre el piso y alto_curva_m se mete hacia adentro en una curva suave, hasta retranqueo_m, y de ahí sube derecho.
    ///   - Es un muro de vidrio oscuro, con una franja de madera oscura en el primer piso (alto_madera_m).
    ///   - Delante del vidrio van las columnas verticales de concreto, que abajo se abren en diagonal siguiendo la misma curva.
    /// Los costados y el fondo quedan lisos, de color blanco hueso. El remate de la cima todavía es plano.
    /// Los datos vienen del campo "frente" que escribe tools/osm-pipeline/detallar_edificios.py.
    /// </summary>
    public static class MapFacadeBuilder
    {
        private const int CurveSlices = 8;

        private static readonly Color SideColor = new Color(0.86f, 0.85f, 0.82f);
        private static readonly Color GlassColor = new Color(0.13f, 0.19f, 0.29f);
        private static readonly Color WoodColor = new Color(0.30f, 0.20f, 0.13f);
        private static readonly Color PillarColor = new Color(0.63f, 0.60f, 0.54f);

        /// <summary>Devuelve false (y no crea nada) si los datos no sirven; entonces el edificio se dibuja como una caja.</summary>
        public static bool Build(Transform parent, string objectName, MapBuilding building)
        {
            MapFacade facade = building.frente;
            List<Vector2> ring = MapGeometry.ToPoints(building.anillo, false);
            int count = ring.Count;
            float height = building.altura;
            if (facade == null || count < 3 || height <= 0f || facade.indice_arista < 0 || facade.indice_arista >= count ||
                facade.columnas < 2 || facade.columna_ancho_m <= 0f || facade.alto_curva_m <= 0.1f)
            {
                return false;
            }

            int i0 = facade.indice_arista;
            int i1 = (i0 + 1) % count;
            int iPrev = (i0 + count - 1) % count;
            int iNext = (i1 + 1) % count;
            Vector2 a = ring[i0];
            Vector2 along = ring[i1] - a;
            float length = along.magnitude;
            if (length < 1f || facade.columnas * facade.columna_ancho_m > length)
            {
                return false;
            }

            along /= length;

            // El contorno va en sentido antihorario: el interior del edificio queda a la izquierda de la arista.
            var inward = new Vector2(-along.y, along.x);
            float curveHeight = Mathf.Min(facade.alto_curva_m, height * 0.5f);
            float depth = Mathf.Max(0f, facade.columna_fondo_m);
            float woodHeight = Mathf.Clamp(facade.alto_madera_m, 0f, curveHeight);

            // Alturas de los cortes: la curva en CurveSlices tramos y, arriba, un solo tramo derecho hasta la cima.
            var heights = new float[CurveSlices + 2];
            for (int k = 0; k <= CurveSlices; k++)
            {
                heights[k] = curveHeight * k / CurveSlices;
            }

            heights[CurveSlices + 1] = height;

            // El muro de vidrio queda 'depth' metros detrás de la superficie de las columnas.
            var levelRings = new List<Vector2>[heights.Length];
            for (int k = 0; k < heights.Length; k++)
            {
                float s = Setback(facade, heights[k], curveHeight) + depth;
                levelRings[k] = new List<Vector2>(ring);
                levelRings[k][i0] = SlideAlongEdge(ring[i0], ring[iPrev], inward, s);
                levelRings[k][i1] = SlideAlongEdge(ring[i1], ring[iNext], inward, s);
            }

            // --- cuerpo: submalla 0 = costados, fondo y tapa; 1 = vidrio; 2 = madera del primer piso ---
            var vertices = new List<Vector3>();
            var triangles = new List<int>[] { new List<int>(), new List<int>(), new List<int>() };
            for (int k = 0; k + 1 < heights.Length; k++)
            {
                float h0 = heights[k];
                float h1 = heights[k + 1];
                for (int e = 0; e < count; e++)
                {
                    Vector2 pa = levelRings[k][e];
                    Vector2 pb = levelRings[k][(e + 1) % count];
                    Vector2 qa = levelRings[k + 1][e];
                    Vector2 qb = levelRings[k + 1][(e + 1) % count];
                    int sub = 0;
                    if (e == i0)
                    {
                        sub = h1 <= woodHeight + 0.01f ? 2 : 1;
                    }

                    AddQuad(vertices, triangles[sub], new Vector3(pa.x, h0, pa.y), new Vector3(qa.x, h1, qa.y),
                        new Vector3(qb.x, h1, qb.y), new Vector3(pb.x, h0, pb.y));
                }
            }

            List<Vector2> topRing = levelRings[heights.Length - 1];
            var topFlat = new float[topRing.Count * 2];
            for (int i = 0; i < topRing.Count; i++)
            {
                topFlat[i * 2] = topRing[i].x;
                topFlat[i * 2 + 1] = topRing[i].y;
            }

            MapGeometry.AddFlatPolygon(vertices, triangles[0], topFlat, height);

            var bodyMesh = new Mesh { name = "Edificio con frente" };
            bodyMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            bodyMesh.SetVertices(vertices);
            bodyMesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
            {
                bodyMesh.SetTriangles(triangles[i], i);
            }

            bodyMesh.RecalculateNormals();
            bodyMesh.RecalculateBounds();

            var body = new GameObject(objectName);
            body.transform.SetParent(parent, false);
            body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            body.AddComponent<MeshCollider>().sharedMesh = bodyMesh;
            body.AddComponent<MeshRenderer>().sharedMaterials = new[]
            {
                MakeMaterial("Coltejer: costados", SideColor),
                MakeMaterial("Coltejer: vidrio", GlassColor),
                MakeMaterial("Coltejer: madera del primer piso", WoodColor),
            };

            // --- columnas: la primera y la última pegadas a las esquinas, las demás repartidas parejo ---
            float width = facade.columna_ancho_m;
            float spacing = (length - width) / (facade.columnas - 1);
            var pillarVertices = new List<Vector3>();
            var pillarTriangles = new List<int>();
            for (int j = 0; j < facade.columnas; j++)
            {
                float lo = j * spacing;
                float hi = lo + width;
                for (int k = 0; k + 1 < heights.Length; k++)
                {
                    float h0 = heights[k];
                    float h1 = heights[k + 1];
                    Vector3 outerLo0 = PillarPoint(a, along, inward, lo, Setback(facade, h0, curveHeight), 0f, h0);
                    Vector3 outerLo1 = PillarPoint(a, along, inward, lo, Setback(facade, h1, curveHeight), 0f, h1);
                    Vector3 outerHi0 = PillarPoint(a, along, inward, hi, Setback(facade, h0, curveHeight), 0f, h0);
                    Vector3 outerHi1 = PillarPoint(a, along, inward, hi, Setback(facade, h1, curveHeight), 0f, h1);
                    Vector3 innerLo0 = PillarPoint(a, along, inward, lo, Setback(facade, h0, curveHeight), depth, h0);
                    Vector3 innerLo1 = PillarPoint(a, along, inward, lo, Setback(facade, h1, curveHeight), depth, h1);
                    Vector3 innerHi0 = PillarPoint(a, along, inward, hi, Setback(facade, h0, curveHeight), depth, h0);
                    Vector3 innerHi1 = PillarPoint(a, along, inward, hi, Setback(facade, h1, curveHeight), depth, h1);

                    AddQuad(pillarVertices, pillarTriangles, outerLo0, outerLo1, outerHi1, outerHi0); // cara de enfrente
                    AddQuad(pillarVertices, pillarTriangles, innerLo0, innerLo1, outerLo1, outerLo0); // costado izquierdo
                    AddQuad(pillarVertices, pillarTriangles, outerHi0, outerHi1, innerHi1, innerHi0); // costado derecho
                }
            }

            var pillarMesh = new Mesh { name = "Columnas del frente" };
            pillarMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            pillarMesh.SetVertices(pillarVertices);
            pillarMesh.SetTriangles(pillarTriangles, 0);
            pillarMesh.RecalculateNormals();
            pillarMesh.RecalculateBounds();

            var pillars = new GameObject("Columnas del frente");
            pillars.transform.SetParent(body.transform, false);
            pillars.AddComponent<MeshFilter>().sharedMesh = pillarMesh;
            pillars.AddComponent<MeshCollider>().sharedMesh = pillarMesh;
            pillars.AddComponent<MeshRenderer>().sharedMaterial = MakeMaterial("Coltejer: columnas de concreto", PillarColor);
            return true;
        }

        // Cuánto se mete hacia adentro la superficie de las columnas a la altura h: curva suave que parte del borde de la
        // base (0 m) y llega a retranqueo_m en alto_curva_m, con el muro ya derecho arriba.
        private static float Setback(MapFacade facade, float h, float curveHeight)
        {
            float t = Mathf.Clamp01(h / curveHeight);
            return facade.retranqueo_m * (2f * t - t * t);
        }

        // Mueve un vértice del frente 's' metros hacia adentro (medidos en la dirección 'inward'), deslizándolo por la arista
        // que lo une con 'neighbor' para que el costado siga pegado al frente.
        private static Vector2 SlideAlongEdge(Vector2 vertex, Vector2 neighbor, Vector2 inward, float s)
        {
            Vector2 edge = vertex - neighbor;
            float edgeLength = edge.magnitude;
            if (edgeLength < 1e-4f)
            {
                return vertex + inward * s;
            }

            edge /= edgeLength;
            float cos = Vector2.Dot(edge, inward);
            if (Mathf.Abs(cos) < 0.2f)
            {
                return vertex + inward * s;
            }

            return vertex + edge * (s / cos);
        }

        // Punto sobre el frente: 'lateral' metros a lo largo desde la esquina, 'setback' hacia adentro, más 'extraDepth' hacia atrás.
        private static Vector3 PillarPoint(Vector2 origin, Vector2 along, Vector2 inward, float lateral, float setback,
            float extraDepth, float h)
        {
            Vector2 p = origin + along * lateral + inward * (setback + extraDepth);
            return new Vector3(p.x, h, p.y);
        }

        // Cuadrilátero visto desde afuera: abajo-izquierda, arriba-izquierda, arriba-derecha, abajo-derecha.
        private static void AddQuad(List<Vector3> vertices, List<int> triangles, Vector3 bottomLeft, Vector3 topLeft,
            Vector3 topRight, Vector3 bottomRight)
        {
            int start = vertices.Count;
            vertices.Add(bottomLeft);
            vertices.Add(topLeft);
            vertices.Add(topRight);
            vertices.Add(bottomRight);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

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
