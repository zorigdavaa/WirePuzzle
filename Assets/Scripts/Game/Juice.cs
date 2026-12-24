using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>Particles of the board. Three systems are made once and reused, so bursts create no objects.</summary>
public class Juice : MonoBehaviour
{
    ParticleSystem chips, sparks, motes;

    // Major pentatonic: any two notes sound good together.
    static readonly int[] scale = { 0, 2, 4, 7, 9 };

    /// <summary>Pitch of a step on a rising scale. Key moves the whole scale up in semitones.</summary>
    public static float Note(int step, int key = 0)
    {
        step = Mathf.Clamp(step, 0, 9);
        return 0.85f * Mathf.Pow(2, (scale[step % 5] + 12 * (step / 5) + key) / 12f);
    }

    void Awake()
    {
        chips = Create("Chips", "confetti", 22, 300);
        var fall = chips.forceOverLifetime;
        fall.enabled = true;
        fall.space = ParticleSystemSimulationSpace.World;
        fall.x = fall.y = 0f;
        fall.z = -9f; // down the screen
        sparks = Create("Sparks", "dot", 23, 300);
        var drag = sparks.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 0.2f;
        drag.dampen = 0.12f;
        CreateMotes();
    }

    ParticleSystem Create(string label, string sprite, int order, int max)
    {
        var system = new GameObject(label).AddComponent<ParticleSystem>();
        system.transform.SetParent(transform, false);
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true; // stays ready for Emit
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.5f, 0.85f), new Keyframe(1, 0)));
        var draw = system.GetComponent<ParticleSystemRenderer>();
        draw.sharedMaterial = Art.ParticleMaterial(sprite);
        draw.sortingOrder = order;
        draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        system.Play();
        return system;
    }

    // Slow lights drifting behind the board, so the screen is never quite still.
    void CreateMotes()
    {
        motes = Create("Motes", "glow", -50, 30);
        motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = motes.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(5, 8);
        main.startSpeed = 0;
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.6f, 1f, 0.35f), new Color(0.5f, 0.9f, 1f, 0.25f));
        main.prewarm = true;
        var emission = motes.emission;
        emission.enabled = true;
        emission.rateOverTime = 3;
        var shape = motes.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(13, 0.1f, 22);
        var move = motes.velocityOverLifetime;
        move.enabled = true;
        move.space = ParticleSystemSimulationSpace.World;
        move.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        move.y = new ParticleSystem.MinMaxCurve(0, 0);
        move.z = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
        var size = motes.sizeOverLifetime;
        size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.3f, 1), new Keyframe(0.7f, 1), new Keyframe(1, 0)));
        motes.Play();
    }

    /// <summary>Keeps the drifting lights around the middle of the screen.</summary>
    public void CenterOn(Vector3 position) => motes.transform.position = position;

    /// <summary>A block breaks: tumbling pieces that fall, and a few sparks.</summary>
    public void Shatter(Vector3 position, Color color)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 way = Random.insideUnitCircle.normalized * Random.Range(1.5f, 4f);
            Chip(position + new Vector3(way.x, 0, way.y) * 0.08f, new Vector3(way.x, 0, way.y + 1.8f), Vary(color), Random.Range(0.45f, 0.75f));
        }
        Spark(position, Color.Lerp(color, Color.white, 0.5f), 4, 3.5f);
    }

    /// <summary>Small dots that fly apart and stop.</summary>
    public void Spark(Vector3 position, Color color, int count, float speed)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 way = Random.insideUnitCircle.normalized * (speed * Random.Range(0.4f, 1f));
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = new Vector3(way.x, 0, way.y), startColor = color,
                startSize = Random.Range(0.1f, 0.22f), startLifetime = Random.Range(0.3f, 0.5f)
            }, 1);
        }
    }

    /// <summary>Confetti shot up the screen from one point.</summary>
    public void Fountain(Vector3 position, float lean, int count, Color[] colors)
    {
        for (int i = 0; i < count; i++)
        {
            var velocity = new Vector3(lean + Random.Range(-3f, 3f), 0, Random.Range(5f, 14f));
            Vector3 from = position + new Vector3(Random.Range(-0.4f, 0.4f), 0, Random.Range(-0.4f, 0.4f));
            Chip(from, velocity, colors[i % colors.Length], Random.Range(1f, 1.7f), 1.5f);
        }
    }

    void Chip(Vector3 position, Vector3 velocity, Color color, float time, float size = 1)
    {
        chips.Emit(new ParticleSystem.EmitParams
        {
            position = position, velocity = velocity, startColor = color, startSize = Random.Range(0.16f, 0.36f) * size,
            startLifetime = time, rotation = Random.Range(0f, 360f), angularVelocity = Random.Range(-500f, 500f)
        }, 1);
    }

    static Color Vary(Color color) => Color.Lerp(color, Color.white, Random.Range(0f, 0.35f));
}
