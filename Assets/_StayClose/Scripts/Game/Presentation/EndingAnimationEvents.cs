// prijíma udalosti z animácie FoxEnding a posiela ich záverečnej sekvencii

using System;
using UnityEngine;

namespace StayClose.Game.Presentation
{
    public class EndingAnimationEvents : MonoBehaviour
    {
        internal Action<string> Fired;

        // Called by the events of the FoxEnding clip. The text says what happens: Fall, Thud or Blood.
        public void EndingEvent(string name) => Fired?.Invoke(name);
    }
}
