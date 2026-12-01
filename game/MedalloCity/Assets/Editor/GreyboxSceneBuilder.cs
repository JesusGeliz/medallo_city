using MedalloCity.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MedalloCity.EditorTools
{
    /// <summary>
    /// Crea con un clic una escena de prueba "gris": piso, cuadras con edificios de cajas,
    /// un personaje y una cámara. Sirve para probar el movimiento antes de tener el mapa real.
    /// Las medidas son ilustrativas, NO son medidas reales de Medellín: las reales llegarán
    /// desde OpenStreetMap en la fase 2.
    /// </summary>
    public static class GreyboxSceneBuilder
    {
        private const string ScenesFolder = "Assets/Scenes";
        private const string ScenePath = "Assets/Scenes/Prototype_Greybox.unity";

        private const int BlocksPerSide = 3;
        private const float BlockSize = 50f;
        private const float StreetWidth = 12f;
        private const int LotsPerBlockSide = 2;
        private const float LotGap = 2f;
        private const float MinBuildingHeight = 8f;
        private const float MaxBuildingHeight = 40f;
        private const float GroundMargin = 30f;
        private const float UnityPlaneSize = 10f;
        private const float PlayerSpawnHeight = 1.1f;
        private const int RandomSeed = 42;

        [MenuItem("Medallo City/Crear escena gris de prueba")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EnsureScenesFolder();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            float cellSize = BlockSize + StreetWidth;
            float totalSize = BlocksPerSide * cellSize + StreetWidth;

            CreateGround(totalSize + GroundMargin * 2f);
            CreateBlocks(cellSize);

            // Primer cruce de calles: entre el bloque central y el siguiente.
            Vector3 spawn = new Vector3(cellSize * 0.5f, PlayerSpawnHeight, cellSize * 0.5f);
            GameObject player = CreatePlayer(spawn);
            SetUpCamera(player.transform);

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = player;

            EditorUtility.DisplayDialog(
                "Medallo City",
                "Escena creada en " + ScenePath + ".\n\nPresiona Play para probar.\n" +
                "W A S D o palanca izquierda: moverse | Shift o gatillo izquierdo: correr | Espacio o botón A: saltar | " +
                "Mouse, flechas o palanca derecha: cámara | Esc: soltar el mouse",
                "Listo");
        }

        private static void EnsureScenesFolder()
        {
            if (!AssetDatabase.IsValidFolder(ScenesFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Scenes");
            }
        }

        private static void CreateGround(float size)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            float scale = size / UnityPlaneSize;
            ground.transform.localScale = new Vector3(scale, 1f, scale);
        }

        private static void CreateBlocks(float cellSize)
        {
            var root = new GameObject("Buildings");
            var random = new System.Random(RandomSeed);

            float lotSize = (BlockSize - LotGap * (LotsPerBlockSide - 1)) / LotsPerBlockSide;
            float centerOffset = (BlocksPerSide - 1) * 0.5f;

            for (int bx = 0; bx < BlocksPerSide; bx++)
            {
                for (int bz = 0; bz < BlocksPerSide; bz++)
                {
                    float blockX = (bx - centerOffset) * cellSize;
                    float blockZ = (bz - centerOffset) * cellSize;

                    for (int lx = 0; lx < LotsPerBlockSide; lx++)
                    {
                        for (int lz = 0; lz < LotsPerBlockSide; lz++)
                        {
                            float lotX = blockX - BlockSize * 0.5f + lotSize * 0.5f + lx * (lotSize + LotGap);
                            float lotZ = blockZ - BlockSize * 0.5f + lotSize * 0.5f + lz * (lotSize + LotGap);
                            float height = MinBuildingHeight +
                                           (float)random.NextDouble() * (MaxBuildingHeight - MinBuildingHeight);

                            GameObject building = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            building.name = "Building_" + bx + bz + lx + lz;
                            building.transform.SetParent(root.transform);
                            building.transform.localScale = new Vector3(lotSize, height, lotSize);
                            building.transform.position = new Vector3(lotX, height * 0.5f, lotZ);
                        }
                    }
                }
            }
        }

        private static GameObject CreatePlayer(Vector3 position)
        {
            GameObject player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "Player";
            player.tag = "Player";
            player.transform.position = position;

            // El CharacterController reemplaza al collider de la cápsula.
            Object.DestroyImmediate(player.GetComponent<Collider>());
            player.AddComponent<CharacterController>();
            player.AddComponent<PlayerController>();
            return player;
        }

        private static void SetUpCamera(Transform playerTransform)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
            }

            var followCamera = camera.gameObject.AddComponent<ThirdPersonCamera>();
            followCamera.SetTarget(playerTransform);
            playerTransform.GetComponent<PlayerController>().SetCamera(camera.transform);
        }
    }
}
