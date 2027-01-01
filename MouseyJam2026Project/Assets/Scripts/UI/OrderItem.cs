using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class OrderItem : MonoBehaviour
{
	public Image[] IngredientsA, IngredientsB;

	public Image CustomerSprite;

	[System.NonSerialized]
	public CustomerOrder Order;

	public GameObject AllIngredientsGood, NotAllIngredientsGood;
	public TMPro.TextMeshProUGUI TimeLabel, QualityLabel;

	public void Bind(CustomerOrder order)
	{
		this.Order = order;

		this.gameObject.SetActive(true);
		this.GetComponent<Animator>().Play("Appear", 1, 0f);

		for (int i = 0; i < this.IngredientsA.Length; i++)
		{
			if (order.Ingredients.Count > i)
			{
				this.IngredientsA[i].gameObject.SetActive(true);
				this.IngredientsA[i].sprite = GameManager.Instance.IngredientSprites[(int)order.Ingredients[i]];
				this.IngredientsA[i].color = Color.white;
			}
			else
			{
				this.IngredientsA[i].gameObject.SetActive(false);
			}
		}

		for (int i = 0; i < this.IngredientsB.Length; i++)
		{
			if (order.Ingredients2.Count > i)
			{
				this.IngredientsB[i].gameObject.SetActive(true);
				this.IngredientsB[i].sprite = GameManager.Instance.IngredientSprites[(int)order.Ingredients2[i]];
				this.IngredientsB[i].color = Color.white;
			}
			else
			{
				this.IngredientsB[i].gameObject.SetActive(false);
			}
		}

		this.CustomerSprite.sprite = order.Customer.FrontFacingSprite.sprite;
		this.CustomerSprite.color = order.Customer.FrontFacingSprite.color;
	}

	public void Unbind()
	{
		this.Order = null;
		this.gameObject.SetActive(false);
	}

	public IEnumerator ShowResults(bool allGood, List<bool> validIngredientsInOrder, float time, float quality)
	{
		this.GetComponent<Animator>().Play("Result");

		this.AllIngredientsGood.SetActive(allGood);
		this.NotAllIngredientsGood.SetActive(!allGood);

		this.TimeLabel.text = $"{(int)time}s";
		this.TimeLabel.color = time < CustomerController.SHORT_WAIT_TIME ? Color.royalBlue : Color.softRed;

		this.QualityLabel.text = $"{(int)quality}%";
		this.QualityLabel.color = quality >= CustomerController.GOOD_QUALITY ? Color.royalBlue : Color.softRed;

		float delay = 1 / validIngredientsInOrder.Count;

		int index = 0;
		for (int i = 0; i < this.Order.Ingredients.Count; i++)
		{
			yield return new WaitForSeconds(delay);

			if (!validIngredientsInOrder[index])
			{
				this.IngredientsA[i].color = Color.softRed;
			}

			index++;
		}

		for (int i = 0; i < this.Order.Ingredients2.Count; i++)
		{
			yield return new WaitForSeconds(delay);

			if (!validIngredientsInOrder[index])
			{
				this.IngredientsB[i].color = Color.softRed;
			}

			index++;
		}
	}

	public void UI_Click()
	{
		GameInterface.Instance.UI_SelectOrder(this.Order);
	}
}