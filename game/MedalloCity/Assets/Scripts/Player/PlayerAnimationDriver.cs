using UnityEngine;

namespace MedalloCity.Player
{
    /// <summary>
    /// Conecta el movimiento del jugador con las animaciones del modelo.
    /// Va en el objeto raíz (Player), el que tiene el CharacterController. El modelo del personaje
    /// es un hijo con su propio Animator, así que se busca en los hijos.
    /// Cada cuadro envía la velocidad horizontal (m/s) al parámetro "Speed" del Animator,
    /// con un suavizado corto para que el paso entre quieto y caminar no sea brusco.
    /// Al empezar un salto activa el trigger "Jump".
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        // Nombres de los parámetros que deben existir en el Animator Controller.
        private const string SpeedParameterName = "Speed";
        private const string JumpTriggerName = "Jump";

        private static readonly int SpeedHash = Animator.StringToHash(SpeedParameterName);
        private static readonly int JumpHash = Animator.StringToHash(JumpTriggerName);

        [Tooltip("Segundos que tarda en acercarse al valor real de velocidad. Más alto = transición más suave.")]
        [SerializeField, Min(0f)] private float speedDampTime = 0.1f;

        [Tooltip("Nombre exacto del estado de salto en el Animator Controller (el cuadro que se llama Jumping).")]
        [SerializeField] private string jumpStateName = "Jumping";

        private CharacterController controller;
        private PlayerController playerController;
        private Animator animator;

        /// <summary>
        /// Verdadero mientras el Animator está en el estado de salto, o entrando o saliendo de él.
        /// Sirve para no aceptar otro salto hasta que la animación anterior terminó de verdad.
        /// </summary>
        public bool JumpAnimationBusy
        {
            get
            {
                if (animator == null)
                {
                    return false;
                }

                if (animator.GetCurrentAnimatorStateInfo(0).IsName(jumpStateName))
                {
                    return true;
                }

                return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName(jumpStateName);
            }
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            playerController = GetComponent<PlayerController>();
            animator = GetComponentInChildren<Animator>();

            if (animator == null)
            {
                Debug.LogWarning(
                    "PlayerAnimationDriver: no se encontró ningún Animator en los hijos de " + name +
                    ". Pon el modelo del personaje dentro de este objeto.", this);
            }
        }

        private void OnEnable()
        {
            playerController.Jumped += OnJumped;
        }

        private void OnDisable()
        {
            playerController.Jumped -= OnJumped;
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

        private void OnJumped()
        {
            if (animator != null)
            {
                animator.SetTrigger(JumpHash);
            }
        }
    }
}
