using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// Project-wide audio playback. Attach this component to an AudioManager
/// GameObject in a scene; the singleton survives scene changes.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [Header("Sound Effects")]
    [SerializeField] private AudioClip buttonHitSound;
    [SerializeField] private float buttonHitSoundVolume = 1.2f;
    [SerializeField] private AudioClip buttonDestroyedSound;
    [SerializeField] private float buttonDestroyedSoundVolume = 1.5f;
    [SerializeField] private AudioClip shieldRemovedSound;
    [SerializeField] private float shieldRemovedSoundVolume = 0.2f;
    [SerializeField] private AudioClip nailDamagedSound;
    [SerializeField] private float nailDamagedSoundVolume = 0.5f;
    [SerializeField] private AudioClip dynamiteExplodeSound;
    [SerializeField] private float dynamiteExplodeSoundVolume = 0.7f;
    [SerializeField] private AudioClip uiButtonSound;
    [SerializeField] private float uiButtonSoundVolume = 0.9f;
    [SerializeField] private AudioClip needleFastMoveSound;
    [SerializeField] private float needleFastMoveSoundVolume = 0.6f;

    [Header("Music")]
    [SerializeField] private AudioClip soundtrack;
    [SerializeField] private float soundtrackVolume = 0.1f;

    private AudioSource audioSource;
    private AudioSource soundtrackSource;
    private readonly List<Button> hookedButtons = new List<Button>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        soundtrackSource = gameObject.AddComponent<AudioSource>();
        soundtrackSource.playOnAwake = false;
        soundtrackSource.loop = true;
        soundtrackSource.spatialBlend = 0f;
        soundtrackSource.volume = soundtrackVolume;

        SceneManager.sceneLoaded += OnSceneLoaded;
        HookSceneButtons();

        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        StartSoundtrack();
    }

    public void PlayButtonHitSound()
    {
        Play(buttonHitSound, buttonHitSoundVolume);
    }

    public void PlayButtonDestroyedSound()
    {
        Play(buttonDestroyedSound, buttonDestroyedSoundVolume);
    }

    public void PlayShieldRemovedSound()
    {
        Play(shieldRemovedSound, shieldRemovedSoundVolume);
    }

    public void PlayNailDamagedSound()
    {
        Play(nailDamagedSound, nailDamagedSoundVolume);
    }

    public void PlayDynamiteExplodeSound()
    {
        Play(dynamiteExplodeSound, dynamiteExplodeSoundVolume);
    }

    public void PlayUIButtonSound()
    {
        Play(uiButtonSound, uiButtonSoundVolume);
    }

    public void PlayNeedleFastMoveSound()
    {
        Play(needleFastMoveSound, needleFastMoveSoundVolume);
    }

    /// <summary>Plays a one-off clip supplied by the caller (e.g. a level's own death sound).</summary>
    public void PlayClip(AudioClip clip, float volume = 1f)
    {
        Play(clip, volume);
    }

    /// <summary>Plays the default soundtrack (no-op if it is already playing).</summary>
    public void StartSoundtrack()
    {
        PlayMusic(soundtrack);
    }

    /// <summary>Puts a clip into the music slot and loops it; keeps playing if it is already the current track.</summary>
    public void PlayMusic(AudioClip clip)
    {
        if (clip == null || soundtrackSource == null)
            return;

        if (soundtrackSource.clip == clip && soundtrackSource.isPlaying)
            return;

        soundtrackSource.clip = clip;
        soundtrackSource.loop = true;
        soundtrackSource.Play();
    }

    public void StopSoundtrack()
    {
        if (soundtrackSource != null)
            soundtrackSource.Stop();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HookSceneButtons();
    }

    private void HookSceneButtons()
    {
        hookedButtons.RemoveAll(button => button == null);
        Button[] sceneButtons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Button button in sceneButtons)
        {
            if (button == null || hookedButtons.Contains(button))
                continue;

            button.onClick.AddListener(PlayUIButtonSound);
            hookedButtons.Add(button);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        foreach (Button button in hookedButtons)
        {
            if (button != null)
                button.onClick.RemoveListener(PlayUIButtonSound);
        }
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip);
    }
    private void Play(AudioClip clip, float volume)
    {
        if (clip != null && audioSource != null)
        {
            audioSource.PlayOneShot(clip, volume);
        }
    }
}
