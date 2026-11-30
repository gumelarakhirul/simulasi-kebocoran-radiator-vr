
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(XRSimpleInteractable))]
public class SteeringHandGrip : MonoBehaviour
{
    [Header("Pengaturan Genggaman")]
    public string handName = "Left Hand";

    [Header("Status Debug")]
    [SerializeField] private bool isHovering = false;
    [SerializeField] private bool isGrabbing = false;

    private XRSimpleInteractable interactable;

    public bool IsHovering => isHovering;
    public bool IsGrabbing => isGrabbing;

    void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();
    }

    void OnEnable()
    {
        if (interactable == null)
            interactable = GetComponent<XRSimpleInteractable>();

        interactable.hoverEntered.AddListener(OnHoverEnter);
        interactable.hoverExited.AddListener(OnHoverExit);

        interactable.selectEntered.AddListener(OnGrab);
        interactable.selectExited.AddListener(OnRelease);
    }

    void OnDisable()
    {
        if (interactable == null) return;

        interactable.hoverEntered.RemoveListener(OnHoverEnter);
        interactable.hoverExited.RemoveListener(OnHoverExit);

        interactable.selectEntered.RemoveListener(OnGrab);
        interactable.selectExited.RemoveListener(OnRelease);

        isHovering = false;
        isGrabbing = false;
    }

    private void OnHoverEnter(HoverEnterEventArgs args)
    {
        isHovering = true;

        Debug.Log(
            handName + " - HOVER TERDETEKSI! " +
            "Interactor: " + args.interactorObject.transform.name
        );
    }

    private void OnHoverExit(HoverExitEventArgs args)
    {
        isHovering = interactable.interactorsHovering.Count > 0;

        Debug.Log(handName + " - HOVER SELESAI");
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        isGrabbing = true;

        Debug.Log(
            handName + " - GRAB BERHASIL! " +
            "Interactor: " + args.interactorObject.transform.name
        );
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        isGrabbing = interactable.interactorsSelecting.Count > 0;

        Debug.Log(handName + " - GRAB DILEPAS");
    }
}
