using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameCursor : MonoBehaviour
{
	private void Start()
	{
		Cursor.visible = false;
	}

	private void Update()
	{
		Vector3 mousePosition = Input.mousePosition;
		mousePosition *= 1920f / Screen.width;
		((RectTransform)this.transform).anchoredPosition = mousePosition;
	}
}
