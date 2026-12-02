using UnityEngine;
using UnityEngine.InputSystem;

namespace MedalloCity.Player
{
    /// <summary>
    /// Hace vibrar el control (gamepad) un momento al aterrizar de un salto. Solo vibra al aterrizar,
    /// nunca al saltar. La fuerza depende del tipo de salto: parado es lo más suave, caminando sube
    /// muy poco y corriendo sube un poco más pero sigue siendo suave. Las caídas desde altura se
    /// añadirán cuando existan esas animaciones.
    /// PlayerController agrega este componente solo si el Player no lo tiene.
    /// </summary>
    public sealed class LandingRumble : MonoBehaviour
    {
        [Header("Salto en el sitio (parado)")]
        [SerializeField, Range(0f, 1f)] private float inPlaceLow = 0.12f;
        [SerializeField, Range(0f, 1f)] private float inPlaceHigh = 0.10f;
        [SerializeField, Min(0f)] private float inPlaceSeconds = 0.12f;

        [Header("Salto caminando (hacia adelante)")]
        [SerializeField, Range(0f, 1f)] private float forwardLow = 0.16f;
        [SerializeField, Range(0f, 1f)] private float forwardHigh = 0.13f;
        [SerializeField, Min(0f)] private float forwardSeconds = 0.13f;

        [Header("Salto corriendo")]
        [SerializeField, Range(0f, 1f)] private float runningLow = 0.22f;
        [SerializeField, Range(0f, 1f)] private float runningHigh = 0.16f;
        [SerializeField, Min(0f)] private float runningSeconds = 0.15f;

        private PlayerController player;
        private Gamepad activePad;
        private float stopTime;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
        }

        private void OnEnable()
        {
            if (player != null)
            {
                player.Landed += OnLanded;
            }
        }

        private void OnDisable()
        {
            if (player != null)
            {
                player.Landed -= OnLanded;
            }

            StopRumble();
        }

        private void Update()
        {
            if (activePad != null && Time.unscaledTime >= stopTime)
            {
                StopRumble();
            }
        }

        private void OnLanded(JumpKind kind)
        {
            Gamepad pad = Gamepad.current;
            if (pad == null)
            {
                return;
            }

            float low;
            float high;
            float seconds;
            switch (kind)
            {
                case JumpKind.Running:
                    low = runningLow;
                    high = runningHigh;
                    seconds = runningSeconds;
                    break;
                case JumpKind.Forward:
                    low = forwardLow;
                    high = forwardHigh;
                    seconds = forwardSeconds;
                    break;
                default:
                    low = inPlaceLow;
                    high = inPlaceHigh;
                    seconds = inPlaceSeconds;
                    break;
            }

            pad.SetMotorSpeeds(low, high);
            activePad = pad;
            stopTime = Time.unscaledTime + seconds;
        }

        private void StopRumble()
        {
            if (activePad != null)
            {
                activePad.ResetHaptics();
                activePad = null;
            }
        }
    }
}
