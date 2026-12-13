using MelonLoader;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.Rendering.HighDefinition;
using System.Collections.Generic;

[assembly: MelonInfo(typeof(PCBS2VRMod.PCBS2VR), "PCBS2VR", "0.2.0", "Sonicsus1324")]
[assembly: MelonGame("Epic Games Publishing", "PCBS2")]

namespace PCBS2VRMod
{
    public class PCBS2VR : MelonMod
    {
        private GameObject vrOrigin;
        private Camera mainCam;
        private GameObject leftHand;
        private GameObject rightHand;
        private LineRenderer laserPointer;

        private bool xrStarted = false;
        private bool snapTurnReady = true;
        private float uiScanTimer = 0f;

        // Tunable VR settings
        private readonly float snapTurnAngle = 45f;
        private readonly float moveSpeed = 2.5f;
        private readonly float rayDistance = 5f;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("[PCBS2VR] Mod Loaded. Waiting for scene...");
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            MelonLogger.Msg($"[PCBS2VR] Scene Loaded: {sceneName}");
            StartXRDisplay();
            SetupVRRig();
        }

        private void StartXRDisplay()
        {
            if (xrStarted) return;

            var displays = new Il2CppSystem.Collections.Generic.List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);

            if (displays.Count > 0)
            {
                displays[0].Start();
                xrStarted = true;
                MelonLogger.Msg("[PCBS2VR] XR Display Started!");
            }
            else
            {
                MelonLogger.Warning("[PCBS2VR] No XR Display found! Check OpenXR DLLs & UnitySubsystemsManifest.json.");
            }
        }

        private void SetupVRRig()
        {
            GameObject player = GameObject.Find("Player");
            mainCam = Camera.main;

            if (mainCam == null)
            {
                MelonLogger.Warning("[PCBS2VR] Camera.main not found in this scene.");
                return;
            }

            // Create VROrigin if missing or destroyed on scene change
            if (vrOrigin == null || vrOrigin.Equals(null))
            {
                vrOrigin = new GameObject("VROrigin");
                Transform parentTarget = player != null ? player.transform : mainCam.transform.parent;
                vrOrigin.transform.SetParent(parentTarget, false);
                vrOrigin.transform.localPosition = mainCam.transform.localPosition;
                vrOrigin.transform.localRotation = Quaternion.identity;

                mainCam.transform.SetParent(vrOrigin.transform, false);
                mainCam.transform.localPosition = Vector3.zero;
                mainCam.transform.localRotation = Quaternion.identity;

                CreateHands();
                MelonLogger.Msg("[PCBS2VR] VROrigin and Tracked Hands created.");
            }

            // Enable HDRP VR rendering
            var hdCam = mainCam.GetComponent<HDAdditionalCameraData>();
            if (hdCam != null)
            {
                hdCam.xrRendering = true;
                MelonLogger.Msg("[PCBS2VR] Enabled HDRP XR Rendering.");
            }

            DisableComponent(mainCam.gameObject, "MouseLook");
            DisableComponent(mainCam.gameObject, "DLSS");
            DisableComponent(mainCam.gameObject, "InGameBlur");
        }

        private void CreateHands()
        {
            // Left Hand placeholder cube
            leftHand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftHand.name = "VR_LeftHand";
            Object.Destroy(leftHand.GetComponent<Collider>());
            leftHand.transform.SetParent(vrOrigin.transform, false);
            leftHand.transform.localScale = new Vector3(0.06f, 0.06f, 0.14f);

            // Right Hand placeholder cube + Laser Pointer
            rightHand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightHand.name = "VR_RightHand";
            Object.Destroy(rightHand.GetComponent<Collider>());
            rightHand.transform.SetParent(vrOrigin.transform, false);
            rightHand.transform.localScale = new Vector3(0.06f, 0.06f, 0.14f);

            laserPointer = rightHand.AddComponent<LineRenderer>();
            laserPointer.startWidth = 0.005f;
            laserPointer.endWidth = 0.002f;
            laserPointer.positionCount = 2;
            laserPointer.material = new Material(Shader.Find("Sprites/Default"));
            laserPointer.startColor = Color.cyan;
            laserPointer.endColor = new Color(0f, 1f, 1f, 0.2f);
        }

        public override void OnUpdate()
        {
            if (!xrStarted || vrOrigin == null || mainCam == null) return;

            UpdateTracking();
            HandleLocomotion();
            UpdateLaserAndInteraction();

            // Periodically convert newly opened ScreenSpace menus to WorldSpace
            uiScanTimer += Time.deltaTime;
            if (uiScanTimer >= 1.0f)
            {
                uiScanTimer = 0f;
                ConvertCanvasesToWorldSpace();
            }
        }

        private void UpdateTracking()
        {
            UpdateNodeTransform(XRNode.Head, mainCam.transform);
            if (leftHand != null) UpdateNodeTransform(XRNode.LeftHand, leftHand.transform);
            if (rightHand != null) UpdateNodeTransform(XRNode.RightHand, rightHand.transform);
        }

        private void UpdateNodeTransform(XRNode node, Transform target)
        {
            InputDevice device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid) return;

            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
                target.localPosition = pos;

            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
                target.localRotation = rot;
        }

        private void HandleLocomotion()
        {
            // Left thumbstick: Smooth movement relative to head direction
            InputDevice leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (leftDevice.isValid && leftDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 moveAxis))
            {
                if (moveAxis.sqrMagnitude > 0.02f)
                {
                    Vector3 forward = mainCam.transform.forward;
                    Vector3 right = mainCam.transform.right;
                    forward.y = 0f;
                    right.y = 0f;
                    forward.Normalize();
                    right.Normalize();

                    Vector3 moveDir = (forward * moveAxis.y + right * moveAxis.x) * moveSpeed * Time.deltaTime;

                    // Moves Player root if found, otherwise moves VROrigin
                    Transform rootToMove = vrOrigin.transform.parent != null ? vrOrigin.transform.parent : vrOrigin.transform;
                    rootToMove.position += moveDir;
                }
            }

            // Right thumbstick: Snap turn
            InputDevice rightDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightDevice.isValid && rightDevice.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 turnAxis))
            {
                if (Mathf.Abs(turnAxis.x) > 0.7f && snapTurnReady)
                {
                    float direction = Mathf.Sign(turnAxis.x);
                    vrOrigin.transform.Rotate(0f, direction * snapTurnAngle, 0f);
                    snapTurnReady = false;
                }
                else if (Mathf.Abs(turnAxis.x) < 0.3f)
                {
                    snapTurnReady = true;
                }
            }
        }

        private void UpdateLaserAndInteraction()
        {
            if (rightHand == null || laserPointer == null) return;

            Vector3 start = rightHand.transform.position;
            Vector3 dir = rightHand.transform.forward;
            Vector3 end = start + dir * rayDistance;

            if (Physics.Raycast(start, dir, out RaycastHit hit, rayDistance))
            {
                end = hit.point;
                laserPointer.startColor = Color.green;

                InputDevice rightDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                if (rightDevice.isValid && rightDevice.TryGetFeatureValue(CommonUsages.triggerButton, out bool triggerPressed) && triggerPressed)
                {
                    // TODO: Hook into PCBS2's part/component interaction method here
                    // Example: hit.collider.SendMessageUpwards("OnInteract", SendMessageOptions.DontRequireReceiver);
                }
            }
            else
            {
                laserPointer.startColor = Color.cyan;
            }

            laserPointer.SetPosition(0, start);
            laserPointer.SetPosition(1, end);
        }

        private void ConvertCanvasesToWorldSpace()
        {
            if (mainCam == null) return;

            var canvases = Object.FindObjectsOfType<Canvas>();
            foreach (var canvas in canvases)
            {
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay || canvas.renderMode == RenderMode.ScreenSpaceCamera)
                {
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.worldCamera = mainCam;

                    // Position floating 1.5m in front of the player at a readable scale
                    RectTransform rt = canvas.GetComponent<RectTransform>();
                    if (rt != null)
                    {
                        rt.localScale = Vector3.one * 0.0012f;
                        rt.position = mainCam.transform.position + mainCam.transform.forward * 1.5f;
                        rt.rotation = Quaternion.LookRotation(rt.position - mainCam.transform.position);
                    }
                    MelonLogger.Msg($"[PCBS2VR] Converted Canvas '{canvas.name}' to WorldSpace.");
                }
            }
        }

        private void DisableComponent(GameObject gameObj, string name)
        {
            var comp = gameObj.GetComponent(name);
            if (comp != null)
            {
                var behaviour = comp.TryCast<Behaviour>();
                if (behaviour != null)
                {
                    behaviour.enabled = false;
                    MelonLogger.Msg($"[PCBS2VR] Disabled Component: {name}");
                }
            }
        }
    }
}
