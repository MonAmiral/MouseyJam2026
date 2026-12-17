using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class OrderItem : MonoBehaviour
{
	public Image[] IngredientsA, IngredientsB;

	public Sprite[] IngredientSprites;

	[System.NonSerialized]
	public CustomerOrder Order;

	public void Bind(CustomerOrder order)
	{
		this.Order = order;

		this.gameObject.SetActive(true);

		for (int i = 0; i < this.IngredientsA.Length; i++)
		{
			if (order.Ingredients.Count > i)
			{
				this.IngredientsA[i].enabled = true;
				this.IngredientsA[i].sprite = this.IngredientSprites[(int)order.Ingredients[i]];
			}
			else
			{
				this.IngredientsA[i].enabled = false;
			}
		}

		for (int i = 0; i < this.IngredientsB.Length; i++)
		{
			if (order.Ingredients2.Count > i)
			{
				this.IngredientsB[i].enabled = true;
				this.IngredientsB[i].sprite = this.IngredientSprites[(int)order.Ingredients2[i]];
			}
			else
			{
				this.IngredientsB[i].enabled = false;
			}
		}
	}

	public void Unbind()
	{
		this.Order = null;
		this.gameObject.SetActive(false);
	}

	public void UI_Click()
	{
		GameInterface.Instance.UI_SelectOrder(this.Order);
	}
}