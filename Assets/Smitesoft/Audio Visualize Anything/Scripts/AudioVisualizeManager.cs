using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

[AddComponentMenu("Audio Visualize Anything/Manager")]
[Cilboxable]
public class AudioVisualizeManager : MonoBehaviour
{

    public enum FrequencyRange
    {
        Low,
        Mid,
        High
    }

    #region Variables
    [SerializeField] private AudioSource audioSource;

    private float[] samplesArray;
    private float[] fullArray;

    //[Header("Audio Stats")]
    [SerializeField] private int tottalAudioSampleLength;
    [SerializeField] private float maximumSampleValue = 0;
    [SerializeField] private float minimumSampleValue = 0;

    [HideInInspector] public float Output_Volume = 0; //API or reference script and use Output
    [HideInInspector] public float Output_Low = 0;
    [HideInInspector] public float Output_Mid = 0;
    [HideInInspector] public float Output_High = 0;
    // Backward-compatible alias for anything already reading the original bass output.
    [HideInInspector] public float Output_Bass = 0;
    // CILBox-safe notification channel. Listeners watch this value instead of
    // relying on UnityEvent.Invoke, which the Basis scene sandbox blocks.
    [HideInInspector] public int Output_Revision = 0;
    [HideInInspector] public bool Output_IsPlaying = false;

    [SerializeField] public float Output; //API
    [FormerlySerializedAs("bassOutput")]
    [SerializeField] private float lowOutput;
    [SerializeField] private float midOutput;
    [SerializeField] private float highOutput;
    [SerializeField] private float maxOutputRecorded;
    [SerializeField] private float minOutputRecorded;

    private float volume = 0;
    private float maxBlockAverageOutput = 0;
    private bool enumSwitched = true; // did I forget to use this? lol
    private float nextAnalysisTime;
    private bool hasPlayed;
    private float lowFilterState;
    private float midFilterState;

    [Header("Beat Setings")]
    [SerializeField] private bool beat;

    public enum InvokeMode
    {
        PlayOnStart,
        Invoke
    }
    [SerializeField] private InvokeMode invokeMode;
    public enum BlockSize
    {
        Small,
        Medium,
        Large,
        XLarge
    }
    [SerializeField] private BlockSize blockSize;


    public enum Algorithm
    {
        ActualVolume,
        AbsoluteVolume,
        ActualPlusOne,
        ActualMinZero, //Add the minimum value to every reading
        StandardizedVolume, //min -1 or Max +1  
        StandardizedBlockVolume,
        Squared, //Square every Value before adding it, acts a littile bit like an RSI
        SquaredWithDirection
    }
    [SerializeField] private Algorithm algorithm = Algorithm.Squared;

    [Tooltip("Read the samples currently being played by the AudioSource. Keep this enabled for streamed audio such as Basis HLS media.")]
    [SerializeField] private bool analyzeLiveOutput = true;

    [Header("Frequency Spectrum")]
    [Tooltip("Analyzes the live AudioSource spectrum so listeners can react to Low, Mid, or High ranges, including streamed Basis HLS audio.")]
    [FormerlySerializedAs("analyzeBassSpectrum")]
    [SerializeField] private bool analyzeFrequencySpectrum = true;
    [Tooltip("Highest frequency included in the Low range.")]
    [FormerlySerializedAs("bassUpperFrequency")]
    [SerializeField, Range(60f, 500f)] private float lowUpperFrequency = 180f;
    [Tooltip("Highest frequency included in the Mid range. Frequencies above this are High.")]
    [SerializeField, Range(500f, 8000f)] private float midUpperFrequency = 2000f;
    [Tooltip("Scales each frequency-range response after it is normalized against the full spectrum.")]
    [FormerlySerializedAs("bassSpectrumGain")]
    [SerializeField, Range(0f, 10f)] private float frequencySpectrumGain = 1f;

    [SerializeField] private bool multiplyByMinusOne;


    [Range(0.01f, .1f)]
    [SerializeField] private float refreshTime = 1f;
    [Range(0f, 1f)]
    [SerializeField] private float PushMultiplierPartOne = 0f;

    [Range(0f, 100f)]
    [SerializeField] private float PushMultiplierPartTwo = 1f;

    [SerializeField] private float tottalMultiplier; // Addition of the two above //Add a editor script to this


    [SerializeField] private bool ClampOutput;
    [Range(-3f, 1f)]
    [SerializeField] private float minOutput = -1f;
    [Range(-1f, 3f)]
    [SerializeField] private float maxOutput = 1f;



    [Header("Subscribe To Events")]
    [SerializeField] private UnityEvent OnVolumeChange;
    [SerializeField] private UnityEvent OnClipEnd;

    #endregion

    private void Start()
    {
        ClipPrep();
        switch (invokeMode)
        {
            case InvokeMode.PlayOnStart:
                beat = true;
                break;
            case InvokeMode.Invoke:
                beat = false;
                break;
            default:
                break;
        }

        nextAnalysisTime = Time.time;
    }

    private void Update()
    {
        if (!beat || audioSource == null || Time.time < nextAnalysisTime)
        {
            return;
        }

        nextAnalysisTime = Time.time + Mathf.Max(0.01f, refreshTime);

        if (audioSource.isPlaying && audioSource.clip != null)
        {
            hasPlayed = true;
            Output_IsPlaying = true;
            tottalAudioSampleLength = audioSource.clip.samples;

            if (analyzeLiveOutput)
            {
                // Basis HLS audio is procedural, so analyze the samples currently
                // leaving the assigned speaker AudioSource.
                audioSource.GetOutputData(samplesArray, 0);
            }
            else
            {
                audioSource.clip.GetData(samplesArray, audioSource.timeSamples);
            }

            volume = 0f;
            AlgorithmSwitcher();
            AnalyzeFrequencySpectrum();
            VolumeHasChange();
        }
        else if (hasPlayed)
        {
            hasPlayed = false;
            ClipHasStopped();
            beat = false;
        }
    }

    private void ClipPrep()
    {
        CalculateTotalMultiplier();

        if (audioSource != null && audioSource.clip != null)
        {
            tottalAudioSampleLength = audioSource.clip.samples;

            // AudioClip.GetData cannot read streamed clips. The legacy statistics
            // pass is only valid when explicitly analysing stored clip data.
            if (!analyzeLiveOutput)
            {
                CalclateAudioStats();
            }
        }

        switch (blockSize)
        {
            case BlockSize.Small:
                samplesArray = new float[256];
                break;
            case BlockSize.Medium:
                samplesArray = new float[512];
                break;
            case BlockSize.Large:
                samplesArray = new float[1024];
                break;
            case BlockSize.XLarge:
                samplesArray = new float[2048];
                break;
            default:
                break;
        }

        lowFilterState = 0f;
        midFilterState = 0f;

        if (!analyzeLiveOutput && audioSource != null && audioSource.clip != null)
        {
            AverageBlockVolumeCalc();
        }

    }


    #region Algorithms and Preferences

    //Algorithm functions
    private void AlgorithmSwitcher()
    {
        switch (algorithm)
        {
            case Algorithm.ActualVolume:
                AlgorithmActualVolume();
                break;
            case Algorithm.AbsoluteVolume:
                AlgorithmAbsoluteVolume();
                break;
            case Algorithm.ActualPlusOne:
                AlgorithmActualPlusOne();
                break;
            case Algorithm.StandardizedVolume:
                AlgorithmStandardizedVolume();
                break;
            case Algorithm.ActualMinZero:
                AlgorithmMinZero();
                break;
            case Algorithm.Squared:
                AlgorithmSquared();
                break;
            case Algorithm.SquaredWithDirection:
                AlgorithmSquaredWithDirection();
                break;
            case Algorithm.StandardizedBlockVolume:
                AlgorithmStandardizedBlockVolume();
                break;
            default:
                break;
        }
    }
    private void AlgorithmActualVolume()
    {
        foreach (var sample in samplesArray)
        {
            volume += sample;
        }

        Output_Volume = volume / samplesArray.Length;
        AdditionalMaths();
    }

    private void AlgorithmAbsoluteVolume()
    {
        foreach (var sample in samplesArray)
        {
            volume += sample;
        }

        Output_Volume = Mathf.Abs(volume / samplesArray.Length);
        AdditionalMaths();
    }

    private void AlgorithmActualPlusOne()
    {
        foreach (var sample in samplesArray)
        {
            volume += (sample + 1f);
        }

        Output_Volume = volume / samplesArray.Length;
        AdditionalMaths();
    }

    private void AlgorithmStandardizedVolume()
    {
        var MaxValue = (Mathf.Max(maximumSampleValue, Mathf.Abs(minimumSampleValue)));

        foreach (var sample in samplesArray)
        {
            if (sample != 0)
            {
                volume += sample / MaxValue; // not sure if I need he Minoutputrecorded
            }
        }

        Output_Volume = volume / samplesArray.Length;
        AdditionalMaths();
    }

    private void AlgorithmMinZero()
    {
        foreach (var sample in samplesArray)
        {
            volume += sample + (-1f * minimumSampleValue);
        }

        Output_Volume = volume / samplesArray.Length;
        AdditionalMaths();
    }

    private void AlgorithmSquared()
    {
        foreach (var sample in samplesArray)
        {
            volume += sample * sample;
        }

        Output_Volume = volume / samplesArray.Length;
        AdditionalMaths();
    }


    private void AlgorithmSquaredWithDirection()
    {
        foreach (var sample in samplesArray)
        {
            if (sample >= 0)
            {
                volume += sample * sample;
            }
            else
            {
                volume += sample * sample * -1;
            }

        }

        Output_Volume = volume / samplesArray.Length;
        AdditionalMaths();
    }


    private void AlgorithmStandardizedBlockVolume()
    {
        var MaxValue = maxBlockAverageOutput;

        foreach (var sample in samplesArray)
        {
            if (sample != 0)
            {
                volume += sample;
            }
        }

        Output_Volume = (volume / MaxValue) / samplesArray.Length;
        AdditionalMaths();
    }

    private void AdditionalMaths()
    {
        Output_Volume *= (PushMultiplierPartOne + PushMultiplierPartTwo);

        if (multiplyByMinusOne)
        {
            Output_Volume *= -1f;
        }
        if (ClampOutput)
        {
            Output_Volume = Mathf.Clamp(Output_Volume, minOutput, maxOutput);
        }

        if (maxOutputRecorded < Output_Volume)
        {
            maxOutputRecorded = Output_Volume;
        }
        else
        if (minOutputRecorded > Output_Volume)
        {
            minOutputRecorded = Output_Volume;
        }


        Output = Output_Volume; //for visualAid //I should make this static instead of averageBlockVolume
    }

    private void AnalyzeFrequencySpectrum()
    {
        if (!analyzeFrequencySpectrum || samplesArray == null || samplesArray.Length == 0)
        {
            Output_Low = 0f;
            Output_Mid = 0f;
            Output_High = 0f;
            Output_Bass = 0f;
            lowOutput = 0f;
            midOutput = 0f;
            highOutput = 0f;
            return;
        }

        // This Basis branch allows AudioSource but not FFTWindow or AudioSettings
        // inside scene CILBox. A compact filter bank separates the same live HLS
        // samples into Low, Mid, and High without those rejected APIs.
        float sampleRate = 48000f;
        if (audioSource != null && audioSource.clip != null && audioSource.clip.frequency > 0)
        {
            sampleRate = audioSource.clip.frequency;
        }

        float maximumCutoff = sampleRate * 0.45f;
        float lowCutoff = Mathf.Clamp(lowUpperFrequency, 20f, maximumCutoff);
        float midCutoff = Mathf.Clamp(
            Mathf.Max(lowCutoff + 1f, midUpperFrequency),
            lowCutoff + 1f,
            maximumCutoff);
        float lowAlpha = 1f - Mathf.Exp((-2f * Mathf.PI * lowCutoff) / sampleRate);
        float midAlpha = 1f - Mathf.Exp((-2f * Mathf.PI * midCutoff) / sampleRate);

        float lowPower = 0f;
        float midPower = 0f;
        float highPower = 0f;

        for (int index = 0; index < samplesArray.Length; index++)
        {
            float sample = samplesArray[index];
            lowFilterState += lowAlpha * (sample - lowFilterState);
            midFilterState += midAlpha * (sample - midFilterState);

            float lowSample = lowFilterState;
            float midSample = midFilterState - lowFilterState;
            float highSample = sample - midFilterState;

            lowPower += lowSample * lowSample;
            midPower += midSample * midSample;
            highPower += highSample * highSample;
        }

        float totalPower = lowPower + midPower + highPower;

        // Keep every band and the full-range output on the same scale so listeners
        // can blend between them predictably with Range Saturation.
        Output_Low = CalculateRangeOutput(lowPower, totalPower);
        Output_Mid = CalculateRangeOutput(midPower, totalPower);
        Output_High = CalculateRangeOutput(highPower, totalPower);
        Output_Bass = Output_Low;
        lowOutput = Output_Low;
        midOutput = Output_Mid;
        highOutput = Output_High;
    }

    private float CalculateRangeOutput(float rangePower, float totalPower)
    {
        float rangeShare = totalPower > 0.000001f
            ? Mathf.Sqrt(rangePower / totalPower)
            : 0f;
        return Mathf.Abs(Output_Volume) * rangeShare * frequencySpectrumGain;
    }

    public float GetFrequencyRangeOutput(FrequencyRange frequencyRange)
    {
        switch (frequencyRange)
        {
            case FrequencyRange.Low:
                return Output_Low;
            case FrequencyRange.Mid:
                return Output_Mid;
            case FrequencyRange.High:
                return Output_High;
            default:
                return Output_Low;
        }
    }


    #endregion



    #region Unity Events
    //events functions

    private void VolumeHasChange()
    {
        Output_Revision++;
    }

    private void ClipHasStopped()
    {
        Output_Volume = 0f;
        Output_Low = 0f;
        Output_Mid = 0f;
        Output_High = 0f;
        Output_Bass = 0f;
        Output = 0f;
        lowOutput = 0f;
        midOutput = 0f;
        highOutput = 0f;
        Output_IsPlaying = false;
        Output_Revision++;
    }

    #endregion


    #region API Functions
    public void BeatToggle() //API
    {
        ClipPrep();
        if (beat)
        {

            beat = false;
        }
        else
        {
            beat = true;
            nextAnalysisTime = Time.time;
        }
    }

    public void BeatToggleOn() //API
    {
        if (!beat)
        {
            ClipPrep();
            beat = true;
            nextAnalysisTime = Time.time;
        }

    }

    public void BeatToggleOff() //API
    {
        ClipPrep();
        beat = false;
        hasPlayed = false;
        ClipHasStopped();
    }

    #endregion






    //Extra functions

    [ContextMenu("CalclateAudioStats")]
    public void CalclateAudioStats()
    {
        fullArray = new float[audioSource.clip.samples];
        audioSource.clip.GetData(fullArray, audioSource.timeSamples);

        foreach (var sample in fullArray)
        {
            if (sample >= maximumSampleValue)
            {
                maximumSampleValue = sample;
            }
            else
            if (sample <= minimumSampleValue)
            {
                minimumSampleValue = sample;
            }
        }
    }


    public void CalculateTotalMultiplier()
    {
        tottalMultiplier = PushMultiplierPartOne + PushMultiplierPartTwo;
    }

    public void AverageBlockVolumeCalc()
    {
        // Streamed/procedural clips (including Basis HLS) cannot be read with
        // AudioClip.GetData. Their live output is handled by GetOutputData and
        // the CILBox-safe filter bank in Update instead.
        if (analyzeLiveOutput || audioSource == null || audioSource.clip == null)
        {
            return;
        }

        float[] samplesBlockArray = new float[256];

        switch (blockSize)
        {
            case BlockSize.Small:
                samplesBlockArray = new float[256];
                break;
            case BlockSize.Medium:
                samplesBlockArray = new float[512];
                break;
            case BlockSize.Large:
                samplesBlockArray = new float[1024];
                break;
            case BlockSize.XLarge:
                samplesBlockArray = new float[2048];
                break;
            default:
                break;
        }

        int blockSizeInt = samplesBlockArray.Length;
        float blockSizeFloat = (float)blockSizeInt;
        float NumberOfBlocksToRun = (float)tottalAudioSampleLength / blockSizeFloat;
        NumberOfBlocksToRun = Mathf.Ceil(NumberOfBlocksToRun) - 1;

        float sampleSum = 0;

        maxBlockAverageOutput = 0;
        for (int i = 0; i < NumberOfBlocksToRun; i++)
        {
            int runMovingAverageFrom = i * blockSizeInt;

            audioSource.clip.GetData(samplesBlockArray, runMovingAverageFrom);
            foreach (var sample in samplesBlockArray)
            {
                sampleSum += Mathf.Abs(sample);
            }

            sampleSum /= samplesBlockArray.Length;

            if (maxBlockAverageOutput < sampleSum)
            {
                maxBlockAverageOutput = sampleSum;
            }
            sampleSum = 0;
        }
    }



    //Editor Functions

    public void RunEditorFunctions()
    {
        CalculateTotalMultiplier();
    }   //Updates on mouse over, do not put anything heavy on processing here
}



