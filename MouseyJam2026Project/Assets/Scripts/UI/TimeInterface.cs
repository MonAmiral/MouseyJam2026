using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class TimeInterface : MonoBehaviour
{
	public static readonly List<TimeInterface> Instances = new List<TimeInterface>();

	public TMPro.TextMeshProUGUI DayLabel;
	public Image TimeGauge;

	private void Awake()
	{
		TimeInterface.Instances.Add(this);
	}

	private void OnDestroy()
	{
		TimeInterface.Instances.Remove(this);
	}

	public static void SetDay(int dayNumber)
	{
		for (int i = 0; i < Instances.Count; i++)
		{
			Instances[i].DayLabel.text = $"Day {dayNumber}";
		}
	}

	public static void SetTime(float timeRatio)
	{
		for (int i = 0; i < Instances.Count; i++)
		{
			Instances[i].TimeGauge.fillAmount = timeRatio;
		}
	}
}