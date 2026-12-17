using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class InteractibleElement : MonoBehaviour
{
	public static List<InteractibleElement> Instances = new List<InteractibleElement>();

	public GameObject HighlightGroup;

	public float Altitude;

	public virtual void Start()
	{
		Instances.Add(this);
	}

	protected virtual void OnDestroy()
	{
		Instances.Remove(this);
	}

	public void Highlight(bool enabled)
	{
		this.HighlightGroup.SetActive(enabled);
	}

	public abstract void Interact(PlayerController player);
}