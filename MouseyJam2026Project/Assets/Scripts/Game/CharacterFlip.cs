using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CharacterFlip : MonoBehaviour
{
	private Vector3 lastPosition;

	public Transform LeftRight;
	public GameObject SpriteShowingBack, SpriteShowingFront;

	private void Start()
	{
		this.lastPosition = this.transform.position;
	}

	private void LateUpdate()
	{
		float movementX = this.transform.position.x - this.lastPosition.x;
		if (movementX != 0)
		{
			this.LeftRight.localScale = new Vector3(Mathf.Sign(movementX), 1, 1);
		}

		float movementY = this.transform.position.y - this.lastPosition.y;
		if (movementY != 0)
		{
			this.SpriteShowingBack.SetActive(movementY > 0);
			this.SpriteShowingFront.SetActive(movementY < 0);
		}

		this.lastPosition = this.transform.position;
	}
}
