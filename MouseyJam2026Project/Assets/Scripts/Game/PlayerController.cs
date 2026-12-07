using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
	public float Speed;
	public Animator Animator;

	private void Start()
	{
		Application.targetFrameRate = 60;
	}

	public void Update()
	{
		Vector3 movement = new Vector3(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")) * this.Speed;
		this.transform.position += movement * Time.deltaTime;

		this.Animator.SetBool("IsMoving", movement.magnitude > 0.1f);
	}

	public void Teleport(Vector3 position)
	{
		this.transform.position = position;
		this.Animator.SetBool("IsMoving", false);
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