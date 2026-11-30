
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

public class HandClickEngineStart : MonoBehaviour
{
    [Header("Referensi")]
    public CarIgnitionController carEngine;
    public Transform cameraOffset;
    public Collider buttonSurface;

    [Header("Pengaturan Klik")]
    public float clickDistance = 0.15f;

    private XRHandSubsystem handSubsystem;

    void Update()
    {
        if (Mouse.current == null)
            return;

        // Hanya ketika klik kiri mouse
        if (!Mouse.current.leftButton.wasPressedThisFrame)
            return;

        if (carEngine == null ||
            cameraOffset == null ||
            buttonSurface == null)
        {
            Debug.LogWarning(
                "Referensi HandClickEngineStart belum lengkap!"
            );
            return;
        }

        FindHandSubsystem();

        if (handSubsystem == null)
        {
            Debug.LogWarning(
                "XR Hands belum aktif atau belum ditemukan."
            );
            return;
        }

        bool leftNear = IsFingerNear(
            handSubsystem.leftHand
        );

        bool rightNear = IsFingerNear(
            handSubsystem.rightHand
        );

        if (leftNear || rightNear)
        {
            Debug.Log("Tombol ENGINE START ditekan!");

            carEngine.StartEngine();
        }
        else
        {
            Debug.Log(
                "Dekatkan ujung jari ke tombol starter."
            );
        }
    }

    void FindHandSubsystem()
    {
        if (handSubsystem != null &&
            handSubsystem.running)
            return;

        handSubsystem = null;

        var subsystems = new List<XRHandSubsystem>();

        SubsystemManager.GetSubsystems(subsystems);

        foreach (var subsystem in subsystems)
        {
            if (subsystem.running)
            {
                handSubsystem = subsystem;
                break;
            }
        }
    }

    bool IsFingerNear(XRHand hand)
    {
        if (!hand.isTracked)
            return false;

        XRHandJoint indexTip =
            hand.GetJoint(XRHandJointID.IndexTip);

        if (!indexTip.TryGetPose(out Pose pose))
            return false;

        Vector3 fingerWorldPosition =
            cameraOffset.TransformPoint(
                pose.position
            );

        Vector3 closestPoint =
            buttonSurface.ClosestPoint(
                fingerWorldPosition
            );

        float distance = Vector3.Distance(
            fingerWorldPosition,
            closestPoint
        );

        return distance <= clickDistance;
    }
}
