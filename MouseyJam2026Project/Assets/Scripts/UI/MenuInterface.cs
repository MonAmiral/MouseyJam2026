using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuInterface : MonoBehaviour
{
	public static bool FirstTime = true;

	public Animator Curtain;

	private void Start()
	{
#if UNITY_STANDALONE_WIN
		Application.targetFrameRate = 60;
#endif

		AudioListener.volume = 0.5f;

		if (MenuInterface.FirstTime)
		{
			MenuInterface.FirstTime = false;
			this.Curtain.Play("Open", 0, 1f);
		}
	}

	private IEnumerator CloseCurtainAndLoadScene(int sceneIndex)
	{
		this.Curtain.Play("Close");

		yield return new WaitForSeconds(1);

		if (sceneIndex >= 0)
		{
			SceneManager.LoadScene(sceneIndex);
		}
		else
		{
			Application.Quit();
		}
	}

	public void UI_Play()
	{
		this.StartCoroutine(this.CloseCurtainAndLoadScene(1));
	}

	public void UI_Quit()
	{
		this.StartCoroutine(this.CloseCurtainAndLoadScene(-1));
	}
}
