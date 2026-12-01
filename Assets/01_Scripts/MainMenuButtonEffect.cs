
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

[RequireComponent(typeof(Button))]
[RequireComponent(typeof(Image))]
public class MainMenuButtonEffect : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler
{
    [Header("Referensi UI")]
    public Image cardImage;
    public Image labelBackground;
    public Image iconImage;
    public TMP_Text labelText;

    [Header("Sprite Card")]
    public Sprite normalSprite;
    public Sprite selectedSprite;

    [Header("Sprite Label Background")]
    public Sprite labelNormalSprite;
    public Sprite labelSelectedSprite;

    [Header("Sprite Icon (Optional)")]
    public Sprite iconNormalSprite;
    public Sprite iconSelectedSprite;

    [Header("Pengaturan Warna")]
    public Color normalColor =
        new Color32(16, 38, 75, 255);

    public Color selectedColor = Color.white;

    [Header("Pengaturan Animasi")]
    public float hoverScale = 1.03f;
    public float pressedScale = 0.96f;
    public float animationSpeed = 15f;

    [Header("Sound Effect (Optional)")]
    public AudioSource audioSource;
    public AudioClip hoverSound;
    public AudioClip clickSound;

    [Range(0f, 1f)]
    public float soundVolume = 0.5f;

    private Button button;
    private RectTransform rectTransform;

    private Vector3 originalScale;
    private Vector3 targetScale;

    private bool isHovered;
    private bool isPressed;

    void Awake()
    {
        button = GetComponent<Button>();
        rectTransform = GetComponent<RectTransform>();

        if (cardImage == null)
            cardImage = GetComponent<Image>();

        if (labelText == null)
            labelText = GetComponentInChildren<TMP_Text>();

        if (normalSprite == null && cardImage != null)
            normalSprite = cardImage.sprite;

        if (labelNormalSprite == null &&
            labelBackground != null)
        {
            labelNormalSprite = labelBackground.sprite;
        }

        if (iconNormalSprite == null && iconImage != null)
            iconNormalSprite = iconImage.sprite;

        button.transition = Selectable.Transition.None;

        originalScale = rectTransform.localScale;
        targetScale = originalScale;
    }

    void OnEnable()
    {
        isHovered = false;
        isPressed = false;

        ApplyVisual();
    }

    void Update()
    {
        if (!button.IsInteractable() &&
            (isHovered || isPressed))
        {
            isHovered = false;
            isPressed = false;

            ApplyVisual();
        }

        rectTransform.localScale = Vector3.Lerp(
            rectTransform.localScale,
            targetScale,
            1f - Mathf.Exp(
                -animationSpeed * Time.unscaledDeltaTime
            )
        );
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!button.IsInteractable())
            return;

        if (!isHovered)
            PlaySound(hoverSound);

        isHovered = true;

        ApplyVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        isPressed = false;

        ApplyVisual();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!button.IsInteractable())
            return;

        isPressed = true;

        ApplyVisual();
        PlaySound(clickSound);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;

        ApplyVisual();
    }

    private void ApplyVisual()
    {
        bool selected = isHovered || isPressed;

        // Mengubah sprite Card.
        if (cardImage != null)
        {
            Sprite targetCard = selected
                ? selectedSprite
                : normalSprite;

            if (targetCard != null)
                cardImage.sprite = targetCard;
        }

        // Mengubah sprite LabelBackground.
        if (labelBackground != null)
        {
            Sprite targetLabel = selected
                ? labelSelectedSprite
                : labelNormalSprite;

            if (targetLabel != null)
                labelBackground.sprite = targetLabel;

            labelBackground.color = Color.white;
        }

        // Mengubah warna tulisan.
        if (labelText != null)
        {
            labelText.color = selected
                ? selectedColor
                : normalColor;
        }

        // Mengubah tampilan Icon.
        if (iconImage != null)
        {
            if (selected && iconSelectedSprite != null)
            {
                iconImage.sprite = iconSelectedSprite;
                iconImage.color = Color.white;
            }
            else if (iconSelectedSprite != null)
            {
                iconImage.sprite = iconNormalSprite;
                iconImage.color = Color.white;
            }
            else
            {
                iconImage.color = selected
                    ? selectedColor
                    : normalColor;
            }
        }

        // Animasi ukuran Button.
        if (isPressed)
        {
            targetScale = originalScale * pressedScale;
        }
        else if (isHovered)
        {
            targetScale = originalScale * hoverScale;
        }
        else
        {
            targetScale = originalScale;
        }
    }

    private void PlaySound(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(
                clip,
                soundVolume
            );
        }
    }

    void OnDisable()
    {
        isHovered = false;
        isPressed = false;

        ApplyVisual();

        if (rectTransform != null)
            rectTransform.localScale = originalScale;
    }
}
