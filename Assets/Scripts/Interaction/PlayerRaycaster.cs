using System;
using System.Collections.Generic;
using HangarGame.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HangarGame.Interaction
{
    public class PlayerRaycaster : MonoBehaviour
    {
        public string CurrentPrompt { get; private set; } = "";

        [SerializeField] private GameManager game;
        [SerializeField] private float maxRayDistance = 45f;
        [SerializeField] private float sphereCastRadius = 0.06f;

        private Camera cam;
        private IInteractable hovered;
        private IInteractable pressed;
        private PointerEventData pointerData;
        private readonly List<RaycastResult> uiResults = new List<RaycastResult>();
        private readonly RaycastHit[] hitBuffer = new RaycastHit[32];

        private void Awake()
        {
            cam = GetComponent<Camera>() ?? Camera.main;
            game ??= GameManager.Instance ?? FindAnyObjectByType<GameManager>();
        }

        private void Update()
        {
            if (cam == null || (game != null && (game.IsGameWon || game.IsGameLost)))
            {
                ClearHover();
                pressed = null;
                return;
            }

            if (GameInput.LeftDown)
            {
                Vector2 mousePos = GameInput.PointerPos;
                if (IsPointerOverHUD(mousePos))
                {
                    ClearHover();
                    pressed = null;
                    return;
                }

                IInteractable target = FindTarget(cam.ScreenPointToRay(mousePos));
                if (target != hovered)
                {
                    ClearHover();
                    hovered = target;
                    hovered?.OnHover(true);
                }

                CurrentPrompt = hovered != null ? hovered.GetPrompt() : "";
                if (hovered != null)
                {
                    pressed = hovered;
                    hovered.OnInteract();
                }
            }
            else if (GameInput.LeftHeld)
            {
                if (pressed != null && pressed.CanInteract())
                    pressed.OnInteractHold();
            }
            else if (pressed != null || hovered != null)
            {
                pressed = null;
                ClearHover();
            }
        }

        private IInteractable FindTarget(Ray ray)
        {
            int rayCount = Physics.RaycastNonAlloc(ray, hitBuffer, maxRayDistance);
            IInteractable direct = PickFirst(hitBuffer, rayCount);
            if (direct != null) return direct;

            int sphereCount = Physics.SphereCastNonAlloc(ray, sphereCastRadius, hitBuffer, maxRayDistance);
            return PickFirst(hitBuffer, sphereCount);
        }

        private static IInteractable PickFirst(RaycastHit[] hits, int count)
        {
            if (count <= 0) return null;
            if (count > 1)
                Array.Sort(hits, 0, count, HitDistanceComparer.Instance);

            for (int i = 0; i < count; i++)
            {
                var col = hits[i].collider;
                if (col == null) continue;
                var target = col.GetComponentInParent<IInteractable>();
                if (target != null && target.CanInteract()) return target;
            }
            return null;
        }

        private sealed class HitDistanceComparer : IComparer<RaycastHit>
        {
            public static readonly HitDistanceComparer Instance = new HitDistanceComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private bool IsPointerOverHUD(Vector2 mousePos)
        {
            if (EventSystem.current == null) return false;
            pointerData ??= new PointerEventData(EventSystem.current);
            pointerData.position = mousePos;
            uiResults.Clear();
            EventSystem.current.RaycastAll(pointerData, uiResults);

            for (int i = 0; i < uiResults.Count; i++)
            {
                var go = uiResults[i].gameObject;
                if (go.GetComponentInParent<Selectable>() != null) return true;
                var canvas = go.GetComponentInParent<Canvas>();
                var graphic = go.GetComponent<Graphic>();
                if (canvas != null && canvas.renderMode != RenderMode.WorldSpace && graphic != null && graphic.raycastTarget)
                    return true;
            }
            return false;
        }

        private void ClearHover()
        {
            hovered?.OnHover(false);
            hovered = null;
            CurrentPrompt = "";
        }
    }
}
