using MedalloCity.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MedalloCity.EditorTools
{
    /// <summary>
    /// Pone el mapa real en la escena abierta: agrega el componente que lo construye, apaga las cuadras
    /// grises de prueba y deja al jugador en una calle cerca del Coltejer.
    /// </summary>
    public static class MapSceneTools
    {
        private const string MapAssetPath = "Assets/Map/coltejer.map.json";
        private const string CatastroMapAssetPath = "Assets/Map/coltejer.catastro.map.json";
        private const string MapObjectName = "Mapa_Coltejer";
        private const float PlayerSpawnHeight = 1.1f;

        [MenuItem("Medallo City/Agregar mapa real (Coltejer) a la escena")]
        public static void AddRealMap()
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(MapAssetPath);
            if (json == null)
            {
                EditorUtility.DisplayDialog("Medallo City",
                    "No encuentro " + MapAssetPath + ".\n\nCorre primero: python tools/osm-pipeline/transform_osm.py",
                    "Entendido");
                return;
            }

            // El mapa con catastro es opcional (no está en el repositorio): se usa solo si el archivo existe.
            var catastroJson = AssetDatabase.LoadAssetAtPath<TextAsset>(CatastroMapAssetPath);
            TextAsset chosen = catastroJson != null ? catastroJson : json;

            MapFile map = JsonUtility.FromJson<MapFile>(chosen.text);
            if (map == null || map.calles == null || map.edificios == null)
            {
                EditorUtility.DisplayDialog("Medallo City", "No pude leer " + MapAssetPath + ".", "Entendido");
                return;
            }

            MapLoader loader = Object.FindFirstObjectByType<MapLoader>();
            if (loader == null)
            {
                var go = new GameObject(MapObjectName);
                Undo.RegisterCreatedObjectUndo(go, "Agregar mapa real");
                loader = go.AddComponent<MapLoader>();
            }

            var serialized = new SerializedObject(loader);
            serialized.FindProperty("mapJson").objectReferenceValue = json;
            serialized.FindProperty("mapJsonWithCatastro").objectReferenceValue = catastroJson;
            serialized.ApplyModifiedProperties();

            // Las cuadras grises de prueba estorban: se apagan (no se borran).
            DeactivateIfFound("Buildings");
            DeactivateIfFound("Ground");

            loader.Build();

            string playerMessage = MovePlayer(map);
            EditorSceneManager.MarkSceneDirty(loader.gameObject.scene);
            Selection.activeGameObject = loader.gameObject;

            EditorUtility.DisplayDialog("Medallo City",
                "Mapa agregado (" + chosen.name + "): " + map.calles.Length + " calles, " + map.edificios.Length + " edificios.\n\n" +
                playerMessage + "\n\nGuarda la escena (Ctrl+S) y presiona Play.\n" +
                "Edificios naranja: altura conocida. Azules: altura de los datos (pisos x 3,5 m). Grises: altura estimada, NO real.",
                "Listo");
        }

        private static void DeactivateIfFound(string objectName)
        {
            GameObject found = GameObject.Find(objectName);
            if (found != null && found.activeSelf)
            {
                Undo.RecordObject(found, "Apagar " + objectName);
                found.SetActive(false);
            }
        }

        private static string MovePlayer(MapFile map)
        {
            GameObject player = GameObject.FindWithTag("Player");
            if (player == null)
            {
                return "No encontré un objeto con el tag Player: no moví al jugador.";
            }

            Vector2 spawn = MapGeometry.FindSpawn(map, MapGeometry.FindLandmarkCenter(map));
            var controller = player.GetComponent<CharacterController>();

            Undo.RecordObject(player.transform, "Mover al jugador");
            if (controller != null)
            {
                controller.enabled = false; // si no, el CharacterController deshace el cambio de posición
            }

            player.transform.position = new Vector3(spawn.x, PlayerSpawnHeight, spawn.y);

            if (controller != null)
            {
                controller.enabled = true;
            }

            return "El jugador queda en una calle a unos " + Mathf.RoundToInt(spawn.magnitude) +
                   " m del centro (x " + Mathf.RoundToInt(spawn.x) + ", z " + Mathf.RoundToInt(spawn.y) + ").";
        }
    }
}
