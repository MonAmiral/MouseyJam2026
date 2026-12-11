using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SpriteOrder : MonoBehaviour
{
	public SpriteRenderer Renderer;
	public int Offset;

	private void Update()
	{
		this.OrderSprite();
	}

	[ContextMenu("Order")]
	private void OrderSprite()
	{
		this.Renderer.sortingOrder = (int)(this.transform.position.y * -10) + this.Offset;
	}
}