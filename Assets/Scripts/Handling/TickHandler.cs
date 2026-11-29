using System;
using UnityEngine;

public class TickHandler : MonoBehaviour
 {
    public static float time = 0f;
    static bool TickFrame;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        time += Time.deltaTime;

        while (time >= 0.1f)
        {
            time -= 0.1f;
            Tick();
        }
    }
    void Tick() {
        ArmyHandler.AttackTick();
    
    }
}
