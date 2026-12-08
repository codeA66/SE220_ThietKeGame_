using System;
using UnityEngine;

namespace DeadCells.RunFlow
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class LevelExitTrigger : MonoBehaviour
    {
        [SerializeField] private RunSession _session;

        public RunSession Session => _session;
        public Func<RunSession, bool> CustomTransitionHandler { get; private set; }

        public void Configure(RunSession session) => _session = session;

        public void SetCustomTransitionHandler(Func<RunSession, bool> handler) => CustomTransitionHandler = handler;

        private void Reset()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box != null)
                box.isTrigger = true;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other == null || _session == null || _session.IsEnded)
                return;

            // Player layer is index 7
            if (other.gameObject.layer != 7 && !other.CompareTag("Player"))
                return;

            if (CustomTransitionHandler != null && CustomTransitionHandler(_session))
                return;

            _session.CompleteRun();
        }
    }
}
