using System.Diagnostics;

namespace PaperDesk.Desktop.Controls;

internal readonly record struct PaperPose(Point Grip, Vector Flex, double Peel, Vector Back, Vector Rear, double FreeGrip = 0, double Shear = 0)
{
    internal static PaperPose Flat => new(new Point(.5, .07), default, 0, default, default);
}

/// <summary>Elastic modes of a paper sheet and the lag of the pages underneath it.</summary>
internal sealed class PaperMotion
{
    private Vector input, flex, flexSpeed, back, backSpeed, rear, rearSpeed;
    private double lift, liftSpeed, pullFraction, freeGrip, shearInput, shear;
    private Point grip;
    private double stackMass, twistVelocity, gust;
    private Vector previousInput;
    private bool held, peeling;
    internal bool Detached { get; private set; }
    internal PaperPose Pose => new(grip, flex, lift, back, rear, freeGrip, shear);

    internal void Hold(Point anchor, bool peel, int sheets = 1)
    {
        stackMass = peel ? 0 : Math.Clamp((sheets - 1) / 4d, 0, 1);
        twistVelocity = gust = 0;
        previousInput = default;
        grip = anchor;
        input = flex = flexSpeed = back = backSpeed = rear = rearSpeed = default;
        lift = liftSpeed = pullFraction = freeGrip = shearInput = shear = 0;
        held = true;
        peeling = peel;
        Detached = false;
    }

    internal void Pull(Vector velocity, double fraction, double lateral = 0)
    {
        // Air drag saturates. A change of direction first pulls on the corner farthest from the hand.
        var speed = velocity.Length;
        var drive = speed < 1 ? default : velocity * (Math.Tanh(speed / 765) / speed);
        gust = Math.Min(1, (drive - previousInput).Length);
        previousInput = drive;
        input = drive * (1 - .34 * stackMass);
        pullFraction = Math.Clamp(fraction, 0, 1);
        Detached |= peeling && pullFraction >= 1;
        shearInput = peeling && !Detached ? lateral * pullFraction :
            Math.Clamp(input.X * .41 + (grip.X - .5) * input.Y * .74, -.72, .72);
    }

    internal void LetGo() => held = false;

    internal void Land(PaperPose pose)
    {
        Hold(pose.Grip, peel: false);
        held = false;
        flex = pose.Flex;
        lift = pose.Peel;
        back = pose.Back;
        rear = pose.Rear;
        freeGrip = pose.FreeGrip;
        shear = pose.Shear;
    }

    internal bool Advance(double seconds, double sincePull)
    {
        var force = held ? input * Math.Exp(-18 * Math.Max(0, sincePull - .035)) : default;
        if (force.LengthSquared < .00005) force = default;
        var impulse = held ? gust * Math.Exp(-24 * Math.Max(0, sincePull)) : 0;
        var curl = !held ? 0 : !peeling
            ? (.108 + .135 * force.Length + .065 * impulse) * (1 - .44 * stackMass)
            : Detached ? .33 + .19 * force.Length + .08 * impulse : Math.Sqrt(pullFraction);
        var free = held && (!peeling || Detached) ? 1d : 0d;
        var twist = held ? shearInput * (peeling && !Detached ? 1 : Math.Exp(-14 * Math.Max(0, sincePull - .03))) : 0;

        // Substeps keep the springs stable on low-refresh displays and after a missed frame.
        var elapsed = Math.Clamp(seconds, 0, .05);
        var steps = Math.Max(1, (int)Math.Ceiling(elapsed * 120));
        var dt = elapsed / steps;
        for (var i = 0; i < steps; i++)
        {
            Spring(ref flex, ref flexSpeed, force, 468 - stackMass * 85, held ? 28 : 24.5, dt);
            Spring(ref back, ref backSpeed, flex * .57, 520, 30, dt);
            Spring(ref rear, ref rearSpeed, back * .56, 480, 30, dt);
            // The pad pushes back on contact. It can flex above the desk but never sinks through it.
            liftSpeed += ((curl - lift) * (held ? 735 : 865) - liftSpeed * (held ? 33 : 38)) * dt;
            lift += liftSpeed * dt;
            if (lift < 0) { lift = 0; liftSpeed *= -.14; }
            freeGrip += (free - freeGrip) * (1 - Math.Exp(-20 * dt));
            twistVelocity += ((twist - shear) * 540 - twistVelocity * 30) * dt;
            shear += twistVelocity * dt;
        }
        if (force != default || flex.LengthSquared + back.LengthSquared + rear.LengthSquared > .00008 ||
            flexSpeed.LengthSquared + backSpeed.LengthSquared + rearSpeed.LengthSquared > .009 ||
            Math.Abs(lift - curl) > .004 || Math.Abs(liftSpeed) > .045 ||
            Math.Abs(free - freeGrip) > .004 || Math.Abs(twist - shear) > .004 || Math.Abs(twistVelocity) > .035) return true;
        flex = back = rear = flexSpeed = backSpeed = rearSpeed = default;
        lift = curl;
        liftSpeed = 0;
        freeGrip = free;
        shear = twist;
        return false;
    }

    private static void Spring(ref Vector value, ref Vector velocity, Vector target, double stiffness, double damping, double dt)
    {
        velocity += ((target - value) * stiffness - velocity * damping) * dt;
        value += velocity * dt;
    }
}

internal sealed class PaperDragResponse(Action<PaperPose> render)
{
    private readonly PaperMotion motion = new();
    private TimeSpan? lastFrame;
    private long lastPull;
    private bool grabbed, rendering;

    internal void Grab(Point anchor, bool peel, int sheets = 1)
    {
        motion.Hold(anchor, peel, sheets);
        grabbed = true;
        lastPull = Stopwatch.GetTimestamp();
        StartRendering();
    }

    internal void Follow(Vector velocity, double fraction, double lateral = 0)
    {
        if (!grabbed) return;
        motion.Pull(velocity, fraction, lateral);
        lastPull = Stopwatch.GetTimestamp();
        StartRendering();
    }

    internal void Release()
    {
        if (!grabbed) return;
        grabbed = false;
        motion.LetGo();
        StartRendering();
    }

    internal void Land(PaperPose pose)
    {
        grabbed = false;
        motion.Land(pose);
        render(pose);
        StartRendering();
    }

    internal void Stop()
    {
        StopRendering();
        grabbed = false;
        motion.LetGo();
    }

    private void StartRendering()
    {
        if (rendering) return;
        rendering = true;
        lastFrame = null;
        CompositionTarget.Rendering += OnFrame;
    }

    private void StopRendering()
    {
        if (!rendering) return;
        rendering = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs args)
    {
        if (args is not RenderingEventArgs frame || lastFrame == frame.RenderingTime) return;
        var dt = lastFrame is TimeSpan previous ? (frame.RenderingTime - previous).TotalSeconds : 1d / 60;
        lastFrame = frame.RenderingTime;
        if (!motion.Advance(dt, Stopwatch.GetElapsedTime(lastPull).TotalSeconds)) StopRendering();
        render(motion.Pose);
    }
}
