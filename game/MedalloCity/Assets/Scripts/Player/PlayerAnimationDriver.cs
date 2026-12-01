using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Conecta el movimiento del jugador con las animaciones del modelo.
    /// Va en el objeto raíz (Player), el que tiene el CharacterController. El modelo del personaje
    /// es un hijo con su propio Animator, así que se busca en los hijos.
    /// Cada cuadro envía la velocidad horizontal (m/s) al parámetro "Speed" del Animator,
    /// con un suavizado corto para que el paso entre quieto y caminar no sea brusco.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        // Nombre del parámetro Float que debe existir en el Animator Controller.
        private const string SpeedParameterName = "Speed";

        private static readonly int SpeedHash = Animator.StringToHash(SpeedParameterName);

        [Tooltip("Segundos que tarda en acercarse al valor real de velocidad. Más alto = transición más suave.")]
        [SerializeField, Min(0f)] private float speedDampTime = 0.1f;

        private CharacterController controller;
        private Animator animator;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            animator = GetComponentInChildren<Animator>();

            if (animator == null)
            {
                Debug.LogWarning(
                    "PlayerAnimationDriver: no se encontró ningún Animator en los hijos de " + name +
                    ". Pon el modelo del personaje dentro de este objeto.", this);
            }
        }

        private void Update()
        {
            if (animator == null)
            {
                return;
            }

            // Solo cuenta el movimiento sobre el piso; subir o caer no es "caminar".
            Vector3 horizontalVelocity = controller.velocity;
            horizontalVelocity.y = 0f;

            animator.SetFloat(SpeedHash, horizontalVelocity.magnitude, speedDampTime, Time.deltaTime);
        }
    }
}
