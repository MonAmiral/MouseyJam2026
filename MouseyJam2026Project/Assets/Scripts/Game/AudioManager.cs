using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
	public static AudioManager Instance;

	public AudioSource Music;
	public AudioSource SFX, SFXPitched;

	private void Awake()
	{
		Instance = this;
	}

	public void PlaySound(AudioClip clip, float volumeScale = 1f)
	{
		this.SFX.PlayOneShot(clip, volumeScale);
	}

	public void PlaySound(AudioClip clip, float minPitch, float maxPitch, float volumeScale = 1f)
	{
		this.SFXPitched.pitch = Random.Range(minPitch, maxPitch);
		this.SFXPitched.PlayOneShot(clip, volumeScale);
	}

	public void PlaySound(AudioClip[] clips, float volumeScale = 1f)
	{
		if (clips == null || clips.Length == 0)
		{
			return;
		}

		this.SFX.PlayOneShot(clips[Random.Range(0, clips.Length)], volumeScale);
	}

	public void PlaySound(AudioClip[] clips, float minPitch, float maxPitch, float volumeScale = 1f)
	{
		if (clips == null || clips.Length == 0)
		{
			return;
		}

		this.SFXPitched.pitch = Random.Range(minPitch, maxPitch);
		this.SFXPitched.PlayOneShot(clips[Random.Range(0, clips.Length)], volumeScale);
	}
}