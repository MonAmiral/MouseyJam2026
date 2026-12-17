using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameInterface : MonoBehaviour
{
	public static GameInterface Instance;

	public OrderItem SelectedOrderItem;

	private void Awake()
	{
		GameInterface.Instance = this;
	}

	private void Start()
	{
		this.SelectedOrderItem.Unbind();
	}

	public void UI_SelectOrder(CustomerOrder order)
	{
		if (this.SelectedOrderItem.Order != order)
		{
			this.SelectedOrderItem.Bind(order);
		}
		else
		{
			this.SelectedOrderItem.Unbind();
		}
	}
}
