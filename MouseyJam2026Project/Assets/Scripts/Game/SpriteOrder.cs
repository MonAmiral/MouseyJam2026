using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SpriteOrder : MonoBehaviour
{
	public int Offset;
	public SpriteRenderer[] Renderers;

	private void Update()
	{
		this.OrderSprite();
	}

	[ContextMenu("Order")]
	private void OrderSprite()
	{
		int order = (int)(this.transform.position.y * -10) + this.Offset;
		foreach (SpriteRenderer renderer in this.Renderers)
		{
			renderer.sortingOrder = order;
		}
	}
}