using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
	public float Speed;
	public Animator Animator;
	public SpriteRenderer[] HeldIngredientsSprites;
	public Sprite[] IngredientSprites;
	private List<Ingredient> heldIngredients = new List<Ingredient>();
	private Vector3 ingredientLastPosition;

	private float altitude;
	private float jumpTime;
	public AnimationCurve JumpCurve;
	public Transform PositionTransform;

	private InteractibleElement hoveredElement;

	private void Start()
	{
		Application.targetFrameRate = 60;
	}

	public void Update()
	{
		this.UpdateMovement();
		this.UpdateJump();
		this.UpdateInteractions();
	}

	private void LateUpdate()
	{
		for (int i = this.HeldIngredientsSprites.Length - 1; i >= 1; i--)
		{
			this.HeldIngredientsSprites[i].transform.localEulerAngles = this.HeldIngredientsSprites[i - 1].transform.localEulerAngles;
		}

		float velocity = (this.HeldIngredientsSprites[0].transform.position.x - this.ingredientLastPosition.x) / Time.deltaTime;
		this.HeldIngredientsSprites[0].transform.localEulerAngles = Vector3.forward * velocity;
		this.ingredientLastPosition = this.HeldIngredientsSprites[0].transform.position;
	}

	private void UpdateMovement()
	{
		Vector3 movement = new Vector3(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")) * this.Speed;
		this.transform.position += movement * Time.deltaTime;

		this.Animator.SetBool("IsMoving", movement.sqrMagnitude > 0);

		if (Mathf.Abs(movement.x) > 0.1f)
		{
			this.Animator.transform.localScale = new Vector3(Mathf.Sign(movement.x), 1, 1);
		}
	}

	private void UpdateJump()
	{
		if (this.altitude > 0)
		{
			this.jumpTime += Time.deltaTime;
			this.altitude += this.JumpCurve.Evaluate(this.jumpTime) * Time.deltaTime;
			this.altitude = Mathf.Min(this.altitude, 5);

			if (this.altitude < 0)
			{
				this.altitude = 0;
				this.jumpTime = 0;
			}

			this.Animator.SetFloat("Altitude", this.altitude);
		}

		if (Input.GetButtonDown("Jump"))
		{
			this.jumpTime = 0;

			if (this.altitude == 0)
			{
				this.altitude = 0.01f;
			}
		}
	}

	private void UpdateInteractions()
	{
		Vector3 myPosition = this.PositionTransform.position;

		InteractibleElement closest = null;
		float shortestDistance = 1f;
		for (int i = 0; i < InteractibleElement.Instances.Count; i++)
		{
			InteractibleElement candidate = InteractibleElement.Instances[i];
			Vector3 toCandidate = myPosition - candidate.transform.position;
			toCandidate.z = 0;

			float distance = toCandidate.magnitude;
			if (distance < shortestDistance)
			{
				shortestDistance = distance;
				closest = candidate;
			}
		}

		if (closest != this.hoveredElement)
		{
			if (this.hoveredElement != null)
			{
				this.hoveredElement.Highlight(false);
			}

			this.hoveredElement = closest;

			if (this.hoveredElement != null)
			{
				this.hoveredElement.Highlight(true);
			}
		}

		if (this.hoveredElement != null && Input.GetKeyDown(KeyCode.E))
		{
			this.hoveredElement.Interact(this);
		}
	}

	public void Teleport(Vector3 position)
	{
		this.transform.position = position;
		this.Animator.SetBool("IsMoving", false);
	}

	public void TryGrabIngredient(Ingredient ingredient)
	{
		if (this.heldIngredients.Count < this.HeldIngredientsSprites.Length)
		{
			this.HeldIngredientsSprites[this.heldIngredients.Count].enabled = true;
			this.HeldIngredientsSprites[this.heldIngredients.Count].sprite = this.IngredientSprites[(int)ingredient];
			this.heldIngredients.Add(ingredient);

			this.Animator.SetBool("IsOverburdened", this.heldIngredients.Count >= this.HeldIngredientsSprites.Length);
		}
	}

	public void ClearIngredients()
	{
		this.heldIngredients.Clear();

		for (int i = 0; i < this.HeldIngredientsSprites.Length; i++)
		{
			this.HeldIngredientsSprites[i].enabled = false;
		}

		this.Animator.SetBool("IsOverburdened", false);
	}

	private void OnTriggerEnter2D(Collider2D collision)
	{
		if (!this.enabled)
		{
			return;
		}

		if (collision.CompareTag("Exit"))
		{
			RoomExit exit = collision.GetComponent<RoomExit>();
			exit.StartCoroutine(CameraController.Instance.Teleport(this, exit));
			this.Animator.Play("Teleport", 1, 0f);
		}
	}
}