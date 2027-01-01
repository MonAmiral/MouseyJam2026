using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class InteractibleElement : MonoBehaviour
{
	public static List<InteractibleElement> Instances = new List<InteractibleElement>();

	public float Altitude;

	public GameObject HighlightGroup;
	public List<Renderer> HighlightRenderers = new List<Renderer>();
	protected MaterialPropertyBlock propertyBlock;

	[System.NonSerialized]
	public bool IsInteractible = true;

	public virtual void Start()
	{
		this.propertyBlock = new MaterialPropertyBlock();

		this.HighlightGroup.SetActive(false);

		Instances.Add(this);
	}

	protected virtual void OnDestroy()
	{
		Instances.Remove(this);
	}

	public void Highlight(bool enabled)
	{
		if (this.HighlightGroup != null)
		{
			this.HighlightGroup.SetActive(enabled);
		}

		this.propertyBlock.SetColor("_Highlight", new Color(1f, 1f, 1f, enabled ? 0.8f : 0f));
		this.propertyBlock.SetFloat("_Width", enabled ? 3 / this.HighlightRenderers[0].transform.lossyScale.y : 0);
		for (int i = 0; i < this.HighlightRenderers.Count; i++)
		{
			this.HighlightRenderers[i].SetPropertyBlock(this.propertyBlock);
		}
	}

	public abstract void Interact(PlayerController player);
}