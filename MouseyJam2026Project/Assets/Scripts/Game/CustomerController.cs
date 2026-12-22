using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomerController : InteractibleElement
{
	public static readonly List<CustomerOrder> ActiveOrders = new List<CustomerOrder>();

	public Rigidbody2D Rigidbody;
	public float Speed = 1f;

	public SpriteRenderer OrderIngredientSprite;
	public Sprite[] OrderIngredientSprites;

	public Animator Animator;
	private Vector3 lastPosition;

	private Vector3 goalPosition;
	private CustomerState currentState = CustomerState.Unset;

	public CustomerOrder Order;

	public override void Start()
	{
		base.Start();

		this.lastPosition = this.transform.position;

		this.currentState = CustomerState.HeadedToOrderPosition;
		this.goalPosition = DiningArea.Instance.PickOrderPosition();
	}

	private void Update()
	{
		switch (this.currentState)
		{
			case CustomerState.HeadedToOrderPosition:
			case CustomerState.HeadedToWaitPosition:
			case CustomerState.HeadedToExitPosition:

				this.Rigidbody.MovePosition(Vector3.MoveTowards(this.transform.position, this.goalPosition, Time.deltaTime * this.Speed));

				if (Vector3.Distance(this.transform.position, this.goalPosition) < 0.25f)
				{
					this.Arrive();
				}

				break;

			case CustomerState.Unset:
			case CustomerState.Ordering:
			case CustomerState.Waiting:
			case CustomerState.ReceivingOrder:
				break;
		}
	}

	private void FixedUpdate()
	{
		this.Animator.SetBool("IsMoving", Vector3.Distance(this.lastPosition, this.transform.position) > Time.fixedDeltaTime / 5f);

		this.lastPosition = this.transform.position;
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();

		CustomerController.ActiveOrders.Remove(this.Order);
	}

	private void Arrive()
	{
		if (this.currentState == CustomerState.HeadedToExitPosition)
		{
			GameObject.Destroy(this.gameObject);
			return;
		}

		this.currentState++;

		switch (this.currentState)
		{
			case CustomerState.Ordering:
				this.StartCoroutine(this.PlaceOrder());
				break;

			case CustomerState.Waiting:
				//this.StartCoroutine(this.ReceiveOrder());
				break;
		}
	}

	private IEnumerator PlaceOrder()
	{
		this.GenerateOrder();

		this.OrderIngredientSprite.color = Color.clear;

		MouseyController.Instance.Animator.Play("ReceiveOrderStart");

		yield return new WaitForSeconds(1.5f);

		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.Order);
		this.Animator.CrossFade("TalkStart", 0.05f);

		yield return new WaitForSeconds(0.5f);

		for (int i = 0; i < this.Order.Ingredients.Count; i++)
		{
			this.OrderIngredientSprite.color = Color.white;
			this.OrderIngredientSprite.sprite = this.OrderIngredientSprites[(int)this.Order.Ingredients[i]];
			yield return new WaitForSeconds(1f);
		}

		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.None);
		this.Animator.CrossFade("Idle", 0.05f);

		yield return new WaitForSeconds(1f);

		MouseyController.Instance.Animator.CrossFade("ReceiveOrderEnd", 0.05f);

		yield return new WaitForSeconds(1f);

		this.currentState = CustomerState.HeadedToWaitPosition;
		this.goalPosition = DiningArea.Instance.PickWaitPosition();

		CustomerController.ActiveOrders.Add(this.Order);
		OrdersInterface.RefreshAll();
	}

	public void GenerateOrder()
	{
		this.Order = new CustomerOrder();

		this.GenerateIngredientsList(this.Order.Ingredients);

		//if (Random.Range(0, 100) < 80)
		//{
		//	this.GenerateIngredientsList(this.Order.Ingredients2);
		//}
	}

	private void GenerateIngredientsList(List<Ingredient> ingredients)
	{
		// TODO: Sandwich or drink or anything.
		ingredients.Add(Ingredient.Bread);

		if (Random.Range(0, 100) < 50)
		{
			ingredients.Add(Ingredient.Lettuce);
		}

		if (Random.Range(0, 100) < 50)
		{
			ingredients.Add(Ingredient.Mustard);
		}

		ingredients.Add(Ingredient.Ham);

		if (Random.Range(0, 100) < 50)
		{
			ingredients.Add(Ingredient.Cheese);
		}

		if (Random.Range(0, 100) < 50)
		{
			ingredients.Add(Ingredient.Mustard);
		}

		ingredients.Add(Ingredient.Bread);
	}

	public override void Interact(PlayerController player)
	{
		if (this.currentState != CustomerState.Waiting)
		{
			return;
		}

		if (!player.HeldIngredients.Contains(Ingredient.CompletedOrder))
		{
			return;
		}

		this.StartCoroutine(this.ReceiveOrder());
	}

	private IEnumerator ReceiveOrder()
	{
		bool orderMatches = CustomerOrder.Compare(this.Order.Ingredients, PlayerController.Instance.IngredientsInBag1) && CustomerOrder.Compare(this.Order.Ingredients2, PlayerController.Instance.IngredientsInBag2);

		// Check if player did #2 first then #1.
		if (!orderMatches)
		{
			orderMatches = CustomerOrder.Compare(this.Order.Ingredients, PlayerController.Instance.IngredientsInBag2) && CustomerOrder.Compare(this.Order.Ingredients2, PlayerController.Instance.IngredientsInBag1);
		}

		bool servedFast = true;
		bool isGoodQuality = true;

		PlayerController.Instance.RemoveHeldCompletedOrderIFN();
		PlayerController.Instance.IngredientsOnCraftingBoard.Clear();
		CraftingPhysicsManager.Instance.DestroyAllIngredients();

		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.Result);
		this.Animator.CrossFade("ThinkWobble", 0.05f);

		yield return new WaitForSeconds(2f);

		if (orderMatches && servedFast && isGoodQuality)
		{
			this.Animator.CrossFade("ResultHappy", 0.05f);
		}
		else if (orderMatches)
		{
			this.Animator.CrossFade("ResultMid", 0.05f);
		}
		else
		{
			this.Animator.CrossFade("ResultAngry", 0.05f);
		}

		this.Animator.CrossFade("ThinkWobble", 0.05f);
		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.None);

		yield return new WaitForSeconds(2f);

		this.currentState = CustomerState.HeadedToExitPosition;
		this.goalPosition = DiningArea.Instance.Entrance.transform.position;
	}

	public enum CustomerState
	{
		Unset,

		HeadedToOrderPosition,
		Ordering,
		HeadedToWaitPosition,
		Waiting,
		ReceivingOrder,
		HeadedToExitPosition,
	}

	private enum BubbleIndex
	{
		None,
		Order,
		Result
	}
}