using UnityEngine;
using UnityEditor; // This is required for Editor scripting

[CustomEditor(typeof(Ball))] // Links this editor script to your Ball script
public class BallEditor : Editor
{
    public override void OnInspectorGUI()
    {
        // Draw all the default variables (bounceCount, courtCenterZ, etc.)
        DrawDefaultInspector();

        // Get a reference to the actual Ball script on the object
        Ball ball = (Ball)target;

        // Create some space before the button
        EditorGUILayout.Space();

        // The Custom Reset Button
        // We use GUI.backgroundColor to make it stand out
        GUI.backgroundColor = Color.cyan;
        if (GUILayout.Button("Reset Ball", GUILayout.Height(30)))
        {
            // This calls your method directly from the Inspector!
            ball.ResetBall();

            // Mark the scene as "dirty" so Unity knows it changed and allows saving
            EditorUtility.SetDirty(ball);
        }
        GUI.backgroundColor = Color.white; // Reset color so other things look normal
    }
}