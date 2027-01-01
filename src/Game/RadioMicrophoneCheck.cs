using System;
using Overwatch.Speech;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Overwatch.Game
{
    internal sealed partial class RadioSettingsPage
    {
        RadioMicrophone testInput;
        TMP_Text testLabel,testResult;
        float testDeadline,testRefresh;
        const string TestPrompt = "Speak for five seconds. This checks the selected input locally. No audio is saved or sent.";

        void BuildMicCheck(RadioSetting item)
        {
            var card=TutorialStack("Microphone check",_rows);
            Image(card,new Color(.08f,.105f,.12f));
            testResult=TutorialText(card,TestPrompt,16,Dim);
            var button=Button(card,"Test microphone",()=>
            {
                if(testInput!=null){StopMicCheck();return;}
                // Do not let a HOTAS mapped to UI Submit start a recording.
                if(!Application.isFocused||!Input.GetMouseButtonUp(0))return;
                StopCapture();
                if(!RadioMicrophone.Open((string)item.Draft,5,out testInput,out string reason))
                {
                    testResult.text=reason;
                    return;
                }
                testDeadline=Time.unscaledTime+5;
                testRefresh=0;
                testLabel.text="Stop test";
                testResult.text="Starting microphone…";
            });
            testLabel=button.GetComponentInChildren<TMP_Text>();
            button.gameObject.AddComponent<LayoutElement>().preferredHeight=38;
        }

        void TickMicCheck()
        {
            if(testInput==null)return;
            if(!Application.isFocused||Input.GetKeyDown(KeyCode.Escape)){StopMicCheck();return;}
            float now=Time.unscaledTime;
            if(now<testRefresh && now<testDeadline)return;
            testRefresh=now+.1f;
            try
            {
                int frames=testInput.Poll();
                if(now>=testDeadline)
                {
                    string issue=testInput.Read(5,out _);
                    if(issue==RadioMicrophone.Short)issue="Too little audio arrived. Reconnect the mic and retry.";
                    StopMicCheck(issue??"Audio detected. Apply your choice, then test selected-channel PTT on Command in flight.");
                    return;
                }
                testInput.Meter(now);
                string level=frames==0 ? "Waiting for audio samples" :
                    (testInput.Heard?"Audio detected":"Mic quiet")+"   "+testInput.PeakDb+" dBFS";
                testResult.text=level+"   ·   "+Math.Ceiling(testDeadline-now)+" s   ·   Local test only";
            }
            catch(Exception){StopMicCheck(RadioMicrophone.ReadFailed);}
        }

        void OnApplicationFocus(bool focused){if(!focused)StopMicCheck();}
        void StopMicCheck(string result="Microphone test stopped.")
        {
            if(testInput==null)return;
            testInput.Dispose();
            testInput=null;
            if(testLabel!=null)testLabel.text="Test microphone";
            if(testResult!=null)testResult.text=result;
        }
    }
}
