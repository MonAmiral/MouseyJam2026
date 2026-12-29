using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class OrdersInterface : MonoBehaviour
{
	public static readonly List<OrdersInterface> Instances = new List<OrdersInterface>();

	public OrderItem[] OrderItems;

	private bool isDirty = true;

	private void Awake()
	{
		OrdersInterface.Instances.Add(this);
	}

	private void OnDestroy()
	{
		OrdersInterface.Instances.Remove(this);
	}

	private void Start()
	{
		for (int i = 0; i < this.OrderItems.Length; i++)
		{
			this.OrderItems[i].Unbind();
		}
	}

	public static void RefreshAll()
	{
		for (int i = 0; i < OrdersInterface.Instances.Count; i++)
		{
			OrdersInterface.Instances[i].isDirty = true;
		}
	}

	public void Update()
	{
		if (this.isDirty)
		{
			this.isDirty = false;
			this.Refresh();
		}
	}

	public void Refresh()
	{
		for (int i = 0; i < this.OrderItems.Length; i++)
		{
			if (i < CustomerController.ActiveOrders.Count)
			{
				this.OrderItems[i].Bind(CustomerController.ActiveOrders[i]);
			}
			else
			{
				this.OrderItems[i].Unbind();
			}
		}
	}
}