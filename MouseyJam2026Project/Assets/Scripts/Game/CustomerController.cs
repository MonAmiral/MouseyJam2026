using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomerController : InteractibleElement
{
	public const float SHORT_WAIT_TIME = 45;
	public const float GOOD_QUALITY = 90;

	public static readonly List<CustomerOrder> ActiveOrders = new List<CustomerOrder>();

	public Rigidbody2D Rigidbody;
	public float Speed = 1f;

	public SpriteRenderer OrderIngredientSprite;

	public Animator Animator;
	private Vector3 lastPosition;

	private Vector3 goalPosition;
	private CustomerState currentState = CustomerState.Unset;
	private float timeSpentWaiting;
	private WaitPosition waitAnchor;
	public AnimationCurve JumpCurve;

	[System.NonSerialized]
	public CustomerOrder Order;

	public SpriteRenderer[] ColoredSprites;
	public Gradient ColorGradient;
	[System.NonSerialized]
	public Color Color = Color.white;

	public SpriteRenderer FrontFacingSprite;
	public SpriteRenderer Arrow;

	public AudioClip EntranceClip;
	public AudioClip BubbleAppearClip, BubbleDisappearClip;
	public AudioClip IngredientAppearClip;
	public AudioClip HappyClip, MidClip, AngryClip;
	public AudioClip OrderTicketClip;

	public bool HasOrdered
	{
		get
		{
			return this.currentState > CustomerState.Ordering;
		}
	}

	private float SFXVolume
	{
		get
		{
			return PlayerController.IsInDiningArea ? 0.75f : 0.1f;
		}
	}

	public override void Start()
	{
		base.Start();

		this.Arrow.enabled = false;

		this.lastPosition = this.transform.position;

		this.currentState = CustomerState.HeadedToOrderPosition;
		this.goalPosition = DiningArea.Instance.PickOrderPosition();

		this.IsInteractible = false;

		AudioManager.Instance.PlaySound(this.EntranceClip, this.SFXVolume);

		if (this.ColoredSprites.Length > 0)
		{
			this.Color = this.ColorGradient.Evaluate(Random.Range(0f, 1f));
			this.propertyBlock.SetColor("_Tint", this.Color);
			foreach (SpriteRenderer renderer in this.ColoredSprites)
			{
				renderer.SetPropertyBlock(this.propertyBlock);
			}
		}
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
			case CustomerState.ReceivingOrder:
				break;

			case CustomerState.Waiting:
				this.timeSpentWaiting += Time.deltaTime;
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

		if (this.currentState < CustomerState.HeadedToExitPosition)
		{
			CustomerController.ActiveOrders.Remove(this.Order);
			OrdersInterface.RefreshAll();
		}

		if (this.waitAnchor != null)
		{
			DiningArea.Instance.WaitPositions.Add(this.waitAnchor);
			this.waitAnchor = null;
		}
	}

	private void Arrive()
	{
		if (this.currentState == CustomerState.HeadedToExitPosition)
		{
			this.Leave();
			return;
		}

		this.currentState++;

		switch (this.currentState)
		{
			case CustomerState.Ordering:
				this.StartCoroutine(this.PlaceOrder());
				break;

			case CustomerState.Waiting:
				this.StartWaiting();
				break;
		}
	}

	private IEnumerator PlaceOrder()
	{
		this.GenerateOrder();

		this.OrderIngredientSprite.color = Color.clear;

		MouseyController.Instance.Animator.Play("ReceiveOrderStart");

		yield return new WaitForSeconds(1.5f);

		AudioManager.Instance.PlaySound(this.BubbleAppearClip, this.SFXVolume);
		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.Order);
		this.Animator.CrossFade("TalkStart", 0.05f);

		yield return new WaitForSeconds(0.5f);

		for (int i = 0; i < this.Order.Ingredients.Count; i++)
		{
			AudioManager.Instance.PlaySound(this.IngredientAppearClip, this.SFXVolume);
			this.OrderIngredientSprite.color = Color.white;
			this.OrderIngredientSprite.sprite = GameManager.Instance.IngredientSprites[(int)this.Order.Ingredients[i]];
			yield return new WaitForSeconds(1f);
		}

		AudioManager.Instance.PlaySound(this.BubbleDisappearClip, this.SFXVolume);
		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.None);
		this.Animator.CrossFade("Idle", 0.05f);

		yield return new WaitForSeconds(1f);

		MouseyController.Instance.Animator.CrossFade("ReceiveOrderEnd", 0.05f);

		yield return new WaitForSeconds(1f);

		this.currentState = CustomerState.HeadedToWaitPosition;
		this.waitAnchor = DiningArea.Instance.PickWaitPosition();
		this.goalPosition = this.waitAnchor.transform.position;
		if (this.waitAnchor.PositionIn != null)
		{
			this.goalPosition = this.waitAnchor.PositionIn.position;
		}

		CustomerController.ActiveOrders.Add(this.Order);
		OrdersInterface.RefreshAll();

		AudioManager.Instance.PlaySound(this.OrderTicketClip, this.SFXVolume);
	}

	public void GenerateOrder()
	{
		this.Order = new CustomerOrder();
		this.Order.Customer = this;

		this.GenerateIngredientsList(this.Order.Ingredients);

		if (Random.Range(0, 100) < 70)
		{
			this.GenerateIngredientsList(this.Order.Ingredients2);
		}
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

		ingredients.Add(Ingredient.Bread);
	}

	private void StartWaiting()
	{
		this.IsInteractible = true;

		if (this.waitAnchor.MakeKinematic)
		{
			this.Rigidbody.bodyType = RigidbodyType2D.Static;
			this.StartCoroutine(this.SmoothlySnapToAnchor());
		}

		if (!string.IsNullOrEmpty(this.waitAnchor.Animation))
		{
			this.Animator.Play(this.waitAnchor.Animation);
		}
	}

	private IEnumerator SmoothlySnapToAnchor()
	{
		Vector3 startPosition = this.transform.position;
		float elapsedTime = 0f;
		while (elapsedTime < 1f)
		{
			elapsedTime += Time.deltaTime;
			this.transform.position = Vector3.Lerp(startPosition, this.waitAnchor.transform.position, this.JumpCurve.Evaluate(elapsedTime));
			yield return null;
		}

		this.GetComponentInChildren<CharacterFlip>().ForceFacing(this.waitAnchor.transform.forward.x, this.waitAnchor.transform.forward.y);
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
		this.IsInteractible = false;
		this.Arrow.enabled = false;

		// Select this client's order in the UI.
		if (GameInterface.Instance.SelectedOrderItem.Order == null || GameInterface.Instance.SelectedOrderItem.Order.Customer != this)
		{
			GameInterface.Instance.UI_SelectOrder(this.Order);
		}

		List<bool> results = new List<bool>();
		int ingredients1Mistakes = CustomerOrder.Compare(this.Order.Ingredients, PlayerController.Instance.IngredientsInBag1, results);
		int ingredients2Mistakes = CustomerOrder.Compare(this.Order.Ingredients2, PlayerController.Instance.IngredientsInBag2, results);
		bool orderMatches = ingredients1Mistakes == 0 && ingredients2Mistakes == 0;

		// Check if player did #2 first then #1.
		if (!orderMatches)
		{
			List<bool> altResults = new List<bool>();
			int altIngredients1Mistakes = CustomerOrder.Compare(this.Order.Ingredients, PlayerController.Instance.IngredientsInBag2, altResults);
			int altIngredients2Mistakes = CustomerOrder.Compare(this.Order.Ingredients2, PlayerController.Instance.IngredientsInBag1, altResults);
			if (altIngredients1Mistakes + altIngredients2Mistakes < ingredients1Mistakes + ingredients2Mistakes)
			{
				results = altResults;
				orderMatches = altIngredients1Mistakes == 0 && altIngredients2Mistakes == 0;
			}
		}

		this.StartCoroutine(GameInterface.Instance.SelectedOrderItem.ShowResults(orderMatches, results, this.timeSpentWaiting, PlayerController.Instance.BagQuality));

		bool servedFast = this.timeSpentWaiting < SHORT_WAIT_TIME;
		bool isGoodQuality = PlayerController.Instance.BagQuality > GOOD_QUALITY;

		PlayerController.Instance.RemoveHeldCompletedOrderIFN();
		PlayerController.Instance.IngredientsInBag1.Clear();
		PlayerController.Instance.IngredientsInBag2.Clear();

		AudioManager.Instance.PlaySound(this.BubbleAppearClip, this.SFXVolume);
		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.Result);
		this.Animator.CrossFade("ThinkWobble", 0.05f);

		if (this.waitAnchor.PositionIn != null)
		{
			this.transform.position = this.waitAnchor.PositionIn.position;
		}

		if (this.waitAnchor.MakeKinematic)
		{
			this.Rigidbody.bodyType = RigidbodyType2D.Dynamic;
		}

		yield return new WaitForSeconds(2f);

		if (orderMatches && servedFast && isGoodQuality)
		{
			this.Animator.CrossFade("ResultHappy", 0.05f);
			AudioManager.Instance.PlaySound(this.HappyClip, this.SFXVolume);
		}
		else if (orderMatches)
		{
			this.Animator.CrossFade("ResultMid", 0.05f);
			AudioManager.Instance.PlaySound(this.MidClip, this.SFXVolume);
		}
		else
		{
			this.Animator.CrossFade("ResultAngry", 0.05f);
			AudioManager.Instance.PlaySound(this.AngryClip, this.SFXVolume);
		}

		AudioManager.Instance.PlaySound(this.BubbleDisappearClip, this.SFXVolume);
		this.Animator.CrossFade("ThinkWobble", 0.05f);
		this.Animator.SetInteger("BubbleShown", (int)BubbleIndex.None);

		if (orderMatches)
		{
			GameManager.Instance.EarnMoneyForOrder(this.Order, servedFast && isGoodQuality);
			yield return new WaitForSeconds(1f);
		}
		else
		{
			GameManager.Instance.ClientsUnsuccessfullyServed++;
		}

		yield return new WaitForSeconds(2f);
		
		CustomerController.ActiveOrders.Remove(this.Order);
		OrdersInterface.RefreshAll();

		this.currentState = CustomerState.HeadedToExitPosition;
		this.goalPosition = DiningArea.Instance.Entrance.transform.position;
		this.GetComponentInChildren<Collider2D>().isTrigger = false;

		if (this.waitAnchor != null)
		{
			DiningArea.Instance.WaitPositions.Add(this.waitAnchor);
			this.waitAnchor = null;
		}
	}

	private void Leave()
	{
		GameObject.Destroy(this.gameObject);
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