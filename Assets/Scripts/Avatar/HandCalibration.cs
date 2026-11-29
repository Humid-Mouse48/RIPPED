using System;
using UnityEngine;

public static class HandCalibration
{
    private const string SpreadKey = "calibration.armspread";
    private const string SizeKey = "calibration.handsize";
    private const string TiltKey = "calibration.tilt";
    private const string RollKey = "calibration.roll";
    private const string TurnKey = "calibration.turn";
    private const string BrightnessKey = "calibration.brightness";

    private static float armSpread = 0.35f;
    private static float handSize = 1.5f;
    private static float tilt;
    private static float roll;
    private static float turn;
    private static float brightness = 1.6f;
    private static bool loaded;

    public static event Action Changed;

    public static float ArmSpread
    {
        get
        {
            Load();
            return armSpread;
        }
        set
        {
            Load();
            armSpread = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(SpreadKey, armSpread);
        }
    }

    public static float HandSize
    {
        get
        {
            Load();
            return handSize;
        }
        set
        {
            Load();
            handSize = Mathf.Clamp(value, 1f, 2.5f);
            PlayerPrefs.SetFloat(SizeKey, handSize);
        }
    }

    public static float Tilt
    {
        get
        {
            Load();
            return tilt;
        }
        set
        {
            Load();
            tilt = Wrap(value);
            PlayerPrefs.SetFloat(TiltKey, tilt);
        }
    }

    public static float Roll
    {
        get
        {
            Load();
            return roll;
        }
        set
        {
            Load();
            roll = Wrap(value);
            PlayerPrefs.SetFloat(RollKey, roll);
        }
    }

    public static float Turn
    {
        get
        {
            Load();
            return turn;
        }
        set
        {
            Load();
            turn = Wrap(value);
            PlayerPrefs.SetFloat(TurnKey, turn);
        }
    }

    public static float Brightness
    {
        get
        {
            Load();
            return brightness;
        }
        set
        {
            Load();
            brightness = Mathf.Clamp(value, 1f, 3f);
            PlayerPrefs.SetFloat(BrightnessKey, brightness);
            Changed?.Invoke();
        }
    }

    public static Quaternion Offset(float side)
    {
        Load();
        return Quaternion.Euler(tilt, turn * side, roll * side);
    }

    private static float Wrap(float degrees)
    {
        float value = degrees % 360f;
        if (value > 180f)
        {
            value -= 360f;
        }
        else if (value < -180f)
        {
            value += 360f;
        }

        return value;
    }

    private static void Load()
    {
        if (loaded)
        {
            return;
        }

        loaded = true;
        armSpread = PlayerPrefs.GetFloat(SpreadKey, armSpread);
        handSize = PlayerPrefs.GetFloat(SizeKey, handSize);
        tilt = PlayerPrefs.GetFloat(TiltKey, 0f);
        roll = PlayerPrefs.GetFloat(RollKey, 0f);
        turn = PlayerPrefs.GetFloat(TurnKey, 0f);
        brightness = PlayerPrefs.GetFloat(BrightnessKey, brightness);
    }
}
