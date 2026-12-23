using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MagicMike.ModSettings;

// Opens beside a colour setting's swatch: a square for how strong and bright the colour is, a bar for its hue and one for how
// see-through it is. The setting changes as they are dragged; a click anywhere else, or Esc, closes it.
internal sealed class ColorPicker : MonoBehaviour
{
	private const float Padding = 14f;

	private const float TitleHeight = 26f;

	private const float Gap = 12f;

	private const float SquareWidth = 270f;

	private const float SquareHeight = 180f;

	private const float BarHeight = 18f;

	private const float BoxWidth = SquareWidth + 2f * Padding;

	private const float BoxHeight = 2f * Padding + TitleHeight + SquareHeight + 2f * BarHeight + 3f * Gap;

	private const int SquareTexels = 64;

	private const int BarTexels = 256;

	private static Texture2D s_square;

	private static Texture2D s_hues;

	private static Texture2D s_fade;

	private readonly Color32[] m_squarePixels = new Color32[SquareTexels * SquareTexels];

	private readonly Vector3[] m_corners = new Vector3[4];

	private RectTransform m_box;

	private TMP_Text m_title;

	private RawImage m_alphaBar;

	private RectTransform m_squareMarker;

	private RectTransform m_hueMarker;

	private RectTransform m_alphaMarker;

	private Image m_squareMarkerFill;

	private Image m_hueMarkerFill;

	private SettingRow m_row;

	// Kept apart from the setting: black and grey have no hue of their own, so reading it back from the colour would lose it
	private float m_hue;

	private float m_saturation;

	private float m_brightness;

	private float m_alpha;

	private float m_drawnHue;

	// The setting's colour when the picker last read or wrote it, to notice it being changed elsewhere
	private Color m_known;

	public bool IsOpen => m_row != null;

	public static ColorPicker Create(Transform parent)
	{
		GameObject root = Widgets.Child(parent, "Color Picker");
		Widgets.Fill(root);
		ColorPicker picker = root.AddComponent<ColorPicker>();
		picker.Build();
		root.SetActive(false);
		return picker;
	}

	private void Build()
	{
		// Behind the box rather than around it, so clicks on the box do not reach it
		Image outside = Widgets.Box(transform, "Outside", Color.clear);
		Widgets.Fill(outside.gameObject);
		outside.gameObject.AddComponent<DragArea>().OnPress = _ => Close();

		Image box = Widgets.Box(transform, "Box", Theme.Panel, Theme.PanelOutline, 2f);
		m_box = (RectTransform)box.transform;
		m_box.sizeDelta = new Vector2(BoxWidth, BoxHeight);

		float top = Padding;
		m_title = Widgets.Label(m_box, "", 17f, Theme.TextBright, bold: true);
		m_title.richText = false;
		PlaceStrip(m_title.gameObject, top, TitleHeight, right: 34f);
		Button close = Widgets.IconButton<CloseIcon>(m_box, 7f);
		Widgets.Place(close.gameObject, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-(Padding + 26f), -(top + 24f)), new Vector2(-Padding, -top));
		close.onClick.AddListener(Close);
		top += TitleHeight + Gap;

		if (s_square == null)
		{
			s_square = NewTexture("Color Square", SquareTexels, SquareTexels);
		}
		RawImage square = Picture(m_box, "Square", s_square);
		PlaceStrip(square.gameObject, top, SquareHeight);
		OnDrag(square, point =>
		{
			m_saturation = point.x;
			m_brightness = point.y;
		});
		(m_squareMarker, m_squareMarkerFill) = Marker(square.transform, 14f, 14f);
		top += SquareHeight + Gap;

		RawImage hues = Picture(m_box, "Hue", Hues());
		PlaceStrip(hues.gameObject, top, BarHeight);
		OnDrag(hues, point => m_hue = point.x);
		(m_hueMarker, m_hueMarkerFill) = Marker(hues.transform, 10f, BarHeight + 6f);
		top += BarHeight + Gap;

		RawImage chequers = Widgets.Chequers(m_box, new Vector2(SquareWidth, BarHeight));
		chequers.raycastTarget = true;
		PlaceStrip(chequers.gameObject, top, BarHeight);
		OnDrag(chequers, point => m_alpha = point.x);
		m_alphaBar = Picture(chequers.transform, "Fade", Fade());
		m_alphaBar.raycastTarget = false;
		Widgets.Fill(m_alphaBar.gameObject);
		(m_alphaMarker, _) = Marker(chequers.transform, 10f, BarHeight + 6f);
	}

	public void Open(SettingRow row, RectTransform swatch)
	{
		m_row = row;
		m_title.text = row.Setting.Name;
		gameObject.SetActive(true);
		transform.SetAsLastSibling();
		MoveBeside(swatch);

		m_hue = m_saturation = 0f;
		m_drawnHue = -1f;
		Read((Color)row.Setting.Entry.BoxedValue);
	}

	public void Close()
	{
		m_row = null;
		gameObject.SetActive(false);
	}

	private void Update()
	{
		if (m_row == null)
		{
			return;
		}
		// The server can lock the setting, or send another value for it, at any time
		if (m_row.Setting.IsReadOnly)
		{
			Close();
			return;
		}
		Color now = (Color)m_row.Setting.Entry.BoxedValue;
		if (!now.Equals(m_known))
		{
			Read(now);
		}
	}

	private void Read(Color color)
	{
		m_known = color;
		Color.RGBToHSV(color, out float hue, out float saturation, out m_brightness);
		if (m_brightness > 0f)
		{
			m_saturation = saturation;
			if (saturation > 0f)
			{
				m_hue = hue;
			}
		}
		m_alpha = color.a;
		Draw();
	}

	private void Write()
	{
		Color color = Color.HSVToRGB(m_hue, m_saturation, m_brightness);
		color.a = m_alpha;
		// Rounded to what the config file can hold, so the colour is the same one after a restart
		color = (Color32)color;
		m_row.SetValue(color);
		m_known = (Color)m_row.Setting.Entry.BoxedValue;
		Draw();
	}

	private void Draw()
	{
		if (m_hue != m_drawnHue)
		{
			m_drawnHue = m_hue;
			DrawSquare();
		}
		Color solid = Color.HSVToRGB(m_hue, m_saturation, m_brightness);
		m_alphaBar.color = solid;
		m_squareMarkerFill.color = solid;
		m_hueMarkerFill.color = Color.HSVToRGB(m_hue, 1f, 1f);
		m_squareMarker.anchorMin = m_squareMarker.anchorMax = new Vector2(m_saturation, m_brightness);
		m_hueMarker.anchorMin = m_hueMarker.anchorMax = new Vector2(m_hue, 0.5f);
		m_alphaMarker.anchorMin = m_alphaMarker.anchorMax = new Vector2(m_alpha, 0.5f);
	}

	// Every strength (across) and brightness (up) of the hue
	private void DrawSquare()
	{
		Color hue = Color.HSVToRGB(m_hue, 1f, 1f);
		for (int y = 0; y < SquareTexels; y++)
		{
			float brightness = y / (SquareTexels - 1f);
			for (int x = 0; x < SquareTexels; x++)
			{
				Color color = Color.Lerp(Color.white, hue, x / (SquareTexels - 1f)) * brightness;
				color.a = 1f;
				m_squarePixels[y * SquareTexels + x] = color;
			}
		}
		s_square.SetPixels32(m_squarePixels);
		s_square.Apply();
	}

	// Under the swatch, or over it where there is no room, and always wholly on screen
	private void MoveBeside(RectTransform swatch)
	{
		const float space = 8f;
		RectTransform area = (RectTransform)transform;
		swatch.GetWorldCorners(m_corners);
		Vector2 bottomLeft = area.InverseTransformPoint(m_corners[0]);
		Vector2 topLeft = area.InverseTransformPoint(m_corners[1]);
		Vector2 room = (area.rect.size - m_box.sizeDelta) / 2f - new Vector2(space, space);
		float x = bottomLeft.x + BoxWidth / 2f;
		float y = bottomLeft.y - space - BoxHeight / 2f;
		if (y < -room.y)
		{
			y = topLeft.y + space + BoxHeight / 2f;
		}
		m_box.anchoredPosition = new Vector2(Mathf.Clamp(x, -room.x, room.x), Mathf.Clamp(y, -room.y, room.y));
	}

	private void OnDrag(Graphic graphic, Action<Vector2> set)
	{
		DragArea area = graphic.gameObject.AddComponent<DragArea>();
		area.OnPress = area.OnMove = point =>
		{
			if (m_row != null)
			{
				set(point);
				Write();
			}
		};
	}

	// Across the box, inside its padding, this far down from its top
	private static void PlaceStrip(GameObject go, float top, float height, float right = 0f)
	{
		Widgets.Place(go, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(Padding, -(top + height)), new Vector2(-(Padding + right), -top));
	}

	private static RawImage Picture(Transform parent, string name, Texture texture)
	{
		RawImage image = Widgets.Child(parent, name).AddComponent<RawImage>();
		image.texture = texture;
		return image;
	}

	// Black, then white, around the colour picked, so it shows up on any colour
	private static (RectTransform, Image) Marker(Transform parent, float width, float height)
	{
		Image black = Widgets.Box(parent, "Marker", Color.black);
		Image white = Widgets.Box(black.transform, "Ring", Color.white);
		Image fill = Widgets.Box(white.transform, "Fill", Color.white);
		black.raycastTarget = white.raycastTarget = fill.raycastTarget = false;
		Widgets.Fill(white.gameObject, 1f);
		Widgets.Fill(fill.gameObject, 2f);
		RectTransform rect = (RectTransform)black.transform;
		rect.sizeDelta = new Vector2(width, height);
		return (rect, fill);
	}

	private static Texture2D Hues()
	{
		if (s_hues == null)
		{
			s_hues = Bar("Color Hues", along => Color.HSVToRGB(along, 1f, 1f));
		}
		return s_hues;
	}

	private static Texture2D Fade()
	{
		if (s_fade == null)
		{
			s_fade = Bar("Color Fade", along => new Color(1f, 1f, 1f, along));
		}
		return s_fade;
	}

	private static Texture2D Bar(string name, Func<float, Color> colorAt)
	{
		Texture2D texture = NewTexture(name, BarTexels, 1);
		Color32[] pixels = new Color32[BarTexels];
		for (int i = 0; i < BarTexels; i++)
		{
			pixels[i] = colorAt(i / (BarTexels - 1f));
		}
		texture.SetPixels32(pixels);
		texture.Apply();
		return texture;
	}

	private static Texture2D NewTexture(string name, int width, int height)
	{
		return new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
		{
			name = "MagicMike " + name,
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp
		};
	}
}

// Reports where the left mouse button is pressed or dragged on it: 0 to 1 across and up, held at the edges
internal sealed class DragArea : MonoBehaviour, IPointerDownHandler, IInitializePotentialDragHandler, IDragHandler
{
	public Action<Vector2> OnPress;

	public Action<Vector2> OnMove;

	public void OnPointerDown(PointerEventData eventData)
	{
		Report(eventData, OnPress);
	}

	// Follows the mouse from the first pixel
	public void OnInitializePotentialDrag(PointerEventData eventData)
	{
		eventData.useDragThreshold = false;
	}

	public void OnDrag(PointerEventData eventData)
	{
		Report(eventData, OnMove);
	}

	private void Report(PointerEventData eventData, Action<Vector2> report)
	{
		RectTransform rect = (RectTransform)transform;
		if (report == null || eventData.button != PointerEventData.InputButton.Left
			|| !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out Vector2 local))
		{
			return;
		}
		report(Rect.PointToNormalized(rect.rect, local));
	}
}
