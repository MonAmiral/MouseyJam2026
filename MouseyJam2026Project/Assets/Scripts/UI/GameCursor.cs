using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameCursor : MonoBehaviour
{
	private void Start()
	{
		Cursor.visible = false;
		Cursor.lockState = CursorLockMode.Confined;
	}

	private void Update()
	{
		((RectTransform)this.transform).position = Input.mousePosition;
	}
}
