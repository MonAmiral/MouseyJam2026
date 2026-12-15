using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MouseyController : MonoBehaviour
{
	public static MouseyController Instance;

	public Animator Animator;

	private void Awake()
	{
		Instance = this;
	}
}
