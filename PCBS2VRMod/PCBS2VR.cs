using MelonLoader;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.Rendering.HighDefinition;

[assembly: MelonInfo(typeof(PCBS2VRMod.PCBS2VR), "PCBS2VR", "1.0.0", "Sonicsus1324")]
[assembly: MelonGame("Epic Games Publishing", "PCBS2")]

namespace PCBS2VRMod
{
    public class PCBS2VR : MelonMod
    {
        private GameObject vrOrigin;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("Initializing PCBS2VR");
            StartXRDisplay();
        }

        private void StartXRDisplay()
        {
            var displays = new Il2CppSystem.Collections.Generic.List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);

            if (displays.Count > 0)
            {
                displays[0].Start();
                MelonLogger.Msg("XR Displays Initialized");
            }
            else
            {
                MelonLogger.Warning("XR Display Not Initialized. Unity XR dlls might not be present");
            }
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            MelonLogger.Msg("Scene Loaded: " + sceneName);
            SetupVRRig();
        }

        private void SetupVRRig()
        {
            GameObject player = GameObject.Find("Player");
            Camera mainCam = Camera.main;

            if (player == null || mainCam == null)
            {
                MelonLogger.Msg("Failed to find player gameobject or main camera. Likely cause is because you aren't in the workshop so try entering one of the 3 modes.");
                return;
            }

            if (vrOrigin == null)
            {
                vrOrigin = new GameObject("VROrigin");
                vrOrigin.transform.SetParent(player.transform, false);
                vrOrigin.transform.localPosition = mainCam.transform.localPosition;
                vrOrigin.transform.localRotation = Quaternion.identity;

                mainCam.transform.SetParent(vrOrigin.transform, false);
                mainCam.transform.localPosition = Vector3.zero;
                mainCam.transform.localRotation = Quaternion.identity;

                MelonLogger.Msg("Created VROrigin gameobject");
            }

            var hdCam = mainCam.GetComponent<HDAdditionalCameraData>();

            if (hdCam != null)
            {
                hdCam.xrRendering = true;
                MelonLogger.Msg("Enabled XR Rendering on the HDRP cam");
            }

            DisableComponent(mainCam.gameObject, "MouseLook");
            DisableComponent(mainCam.gameObject, "DLSS");
            DisableComponent(mainCam.gameObject, "InGameBlur");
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
                    MelonLogger.Msg("Disabled Component: " + name);
                }
            }
        }
    }
}
