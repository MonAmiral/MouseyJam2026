using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ShopInterface : MonoBehaviour
{
	public static ShopInterface Instance;

	public Animator Animator;

	public List<GameObject> Pages;
	public List<Button> Tabs;
	public GameObject DefaultPage;
	public Button PreviousPage, NextPage;

	public AudioClip[] PageClips;
	private bool hasInitialized;

	private int pageIndex;

	private void Awake()
	{
		Instance = this;
	}

	private void OnEnable()
	{
		this.UI_ShowPage(this.Pages.IndexOf(this.DefaultPage));
		this.hasInitialized = true;
	}

	public void ShowFromRecap()
	{
		this.Animator.Play("HideResultsShowShop");
	}

	public void ShowFromDeco()
	{
		this.Animator.Play("HideDecoShowShop");
	}

	public void UI_ShowPage(int index)
	{
		this.pageIndex = index;

		for (int i = 0; i < this.Pages.Count; i++)
		{
			this.Pages[i].SetActive(i == index);
			this.Tabs[i].interactable = i != index;
		}

		this.PreviousPage.interactable = index > 0;
		this.NextPage.interactable = index < this.Pages.Count - 1;

		if (this.hasInitialized)
		{
			AudioManager.Instance.PlaySound(this.PageClips, 0.8f, 1.2f);
		}
	}

	public void UI_ChangePage(int change)
	{
		this.UI_ShowPage(this.pageIndex + change);
	}

	public void UI_GoToDecorationScreen()
	{
		DecorationInterface.Instance.ShowFromShop();
	}

	public void UI_GoToNextDay()
	{
		this.Animator.Play("HideShop");
		GameManager.Instance.UI_GoToNextDay();
	}
}