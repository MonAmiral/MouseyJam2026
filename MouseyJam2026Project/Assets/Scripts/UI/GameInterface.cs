using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameInterface : MonoBehaviour
{
	public static GameInterface Instance;

	public OrderItem SelectedOrderItem;

	public TMPro.TextMeshProUGUI MoneyLabel;
	public AnimatedGain MoneyGain, TipGain;

	private void Awake()
	{
		GameInterface.Instance = this;
	}

	private void Start()
	{
		this.SelectedOrderItem.Unbind();
	}

	private void Update()
	{
		if (Input.GetKeyDown(KeyCode.Escape))
		{
			if (CraftingInterface.Instance.IsVisible)
			{
				CraftingInterface.Instance.UI_Close();
			}
		}
	}

	public void RefreshMoney()
	{
		this.MoneyLabel.text = GameManager.Instance.Money.ToString("0.00");
	}

	public void ShowDayRecap()
	{
		// Refresh fields.

		// Play anim.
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

	public void UI_CloseDayRecap()
	{

	}
}
