using System.Threading.Tasks;
using UnityEngine;
using Passage = SwarmRogue.RoomGeometry.Passage;

namespace SwarmRogue
{
    /// <summary>
    /// Takes the player from room to room. When a room is clear its exits open. Walk into one and the gate behind
    /// you closes; while you can only see the corridor, the next room is swapped in around it, turned so that the
    /// corridor stays exactly where it was on screen. Then the gate ahead opens.
    /// The next room is prepared on another thread as soon as the current one starts.
    /// </summary>
    [DefaultExecutionOrder(50)] // after the player has moved
    public class RoomChain : MonoBehaviour
    {
        const float SwapDepth = 3.8f;           // this far into the corridor there is no turning back
        const float CorridorReach = 2.6f;       // how far behind the player the camera gets in a corridor
        const float EnteredDistance = 3f;       // this far from the entrance it seals and the fight begins

        enum Step { Fighting, ChoosingDoor, GateClosing, GateOpening, Arriving }

        Step step = Step.Fighting;
        float timer;
        int chosen;
        Task<Room> nextRoom;
        TopDownCamera cam;
        Light sun;

        static GameManager G => GameManager.I;

        /// <summary>True when the next room is ready and going through a door won't have to wait.</summary>
        public bool NextIsReady => nextRoom != null && nextRoom.IsCompleted;

        public void Begin(TopDownCamera camera, Light light)
        {
            cam = camera;
            sun = light;
            PrepareNext();
        }

        void PrepareNext()
        {
            var rng = new RunRng(G.Rng.Seed, G.Rng.Floor, G.Rng.Room + 1);
            nextRoom = Task.Run(() => RoomBuilder.Generate(rng));
        }

        /// <summary>The room is clear: let the player pick a door.</summary>
        public void OpenExits()
        {
            step = Step.ChoosingDoor;
            for (int i = 1; i < G.View.Doors.Length; i++)
            {
                G.View.Doors[i].Seal.Open();
                G.Room.Shape.Passages[i].Open = true;
            }
        }

        void Update()
        {
            if (Time.deltaTime <= 0f || G == null) return;
            timer += Time.deltaTime;
            var p = G.Player.transform.position;
            var passages = G.Room.Shape.Passages;
            float reach = float.MaxValue;
            bool low = false;

            switch (step)
            {
                case Step.ChoosingDoor:
                    for (int i = 1; i < passages.Count; i++)
                    {
                        bool inside = passages[i].Contains(p.x, p.z);
                        passages[i].CameraOpen = inside;
                        if (!inside) continue;
                        float depth = passages[i].Depth(p.x, p.z);
                        reach = Mathf.Lerp(cam.Distance, CorridorReach, depth / 3.5f);
                        low = true;
                        if (depth < SwapDepth) continue;
                        chosen = i;
                        passages[i].From = Passage.GateDepth;
                        G.View.Doors[i].NearGate.Close();
                        Next(Step.GateClosing);
                    }
                    break;

                case Step.GateClosing:
                    reach = CorridorReach;
                    low = true;
                    if (timer > SlidingDoor.Seconds + 0.05f) Swap();
                    break;

                case Step.GateOpening:
                    reach = CorridorReach;
                    low = true;
                    if (timer < SlidingDoor.Seconds) break;
                    passages[0].From = Passage.IntoRoom;
                    Next(Step.Arriving);
                    break;

                case Step.Arriving:
                    reach = CorridorReach;
                    low = true;
                    if (passages[0].Contains(p.x, p.z)) break;
                    if (new Vector2(p.x - passages[0].Door.x, p.z - passages[0].Door.y).magnitude < EnteredDistance) break;
                    passages[0].Open = false;
                    G.View.Doors[0].Seal.Close();
                    Next(Step.Fighting);
                    G.Spawner.StartFight();
                    break;
            }
            cam.Limit(reach, low ? RoomBuilder.DoorHeight - 0.4f : float.MaxValue);
        }

        void Next(Step s)
        {
            step = s;
            timer = 0f;
        }

        void Swap()
        {
            var from = G.Room.Shape.Passages[chosen];
            G.EnterRoom(nextRoom.Result, G.Offers[chosen - 1]); // waits here in the rare case it isn't ready yet
            var to = G.Room.Shape.Passages[0];
            to.Open = to.CameraOpen = true;
            to.From = Passage.GateDepth;

            // Walking out of the old room is walking into the new one, from the other end of the corridor.
            var turn = Quaternion.FromToRotation(Flat(from.Out), -Flat(to.Out));
            if (Vector3.Dot(Flat(from.Out), Flat(to.Out)) > 0.9999f) turn = Quaternion.Euler(0f, 180f, 0f);
            turn = Quaternion.Euler(0f, turn.eulerAngles.y, 0f);
            Vector3 oldDoor = Flat(from.Door), newEnd = Flat(to.Door + to.Out * Passage.Length);
            Vector3 Map(Vector3 v) => turn * (v - oldDoor) + newEnd;

            G.Player.Warp(Map(G.Player.transform.position), turn);
            cam.Warp(Map, turn.eulerAngles.y);
            if (sun != null) sun.transform.rotation = turn * sun.transform.rotation; // keeps the light on the player the same

            G.View.Doors[0].NearGate.Open();
            PrepareNext();
            Next(Step.GateOpening);
        }

        static Vector3 Flat(Vector2 v) => new Vector3(v.x, 0f, v.y);
    }
}
