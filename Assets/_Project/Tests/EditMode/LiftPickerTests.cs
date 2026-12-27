using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>D73 (owner A11): every lift model has a profile picture, and the player chooses among them.</summary>
    public class LiftPickerTests
    {
        [Test]
        public void EveryLiftModel_HasItsOwnPicture_AndNothingOfTheStageStays()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var material = new Material(Shader.Find(ChairMeshFactory.ShaderName)) { enableInstancing = true };
            var sun = new GameObject("Picture test sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(45f, 30f, 0f);
            int objects = Resources.FindObjectsOfTypeAll<GameObject>().Length;
            var pictures = new LiftPictures();
            try
            {
                Assert.IsNull(pictures.Find(LiftPreset.Gondola), "none before they are taken");
                int taken = 0;
                while (pictures.TakeNext(material)) taken++;
                Assert.AreEqual(LiftPreset.All.Count, taken, "one at a time");
                Assert.AreEqual(objects, Resources.FindObjectsOfTypeAll<GameObject>().Length, "the stage is taken down again");

                var shots = LiftPreset.All.Select(p => pictures.Find(p).GetPixels32()).ToArray();
                for (int i = 0; i < shots.Length; i++)
                {
                    var preset = LiftPreset.All[i];
                    Assert.AreEqual((LiftPictures.Width, LiftPictures.Height), (pictures.Find(preset).width, pictures.Find(preset).height));
                    // Snow, trees and the lift: light and dark in every picture.
                    int light1 = shots[i].Count(c => c.r + c.g + c.b > 520), dark = shots[i].Count(c => c.r + c.g + c.b < 200);
                    Assert.Greater(light1, shots[i].Length / 20, preset.Name + ": snow");
                    Assert.Greater(dark, shots[i].Length / 100, preset.Name + ": trees and steel");
                    for (int k = 0; k < i; k++)
                    {
                        int different = 0;
                        for (int p = 0; p < shots[i].Length; p += 7)
                            if (Mathf.Abs(shots[i][p].r - shots[k][p].r) + Mathf.Abs(shots[i][p].g - shots[k][p].g) + Mathf.Abs(shots[i][p].b - shots[k][p].b) > 60) different++;
                        Assert.Greater(different, shots[i].Length / 7 / 50, $"{preset.Name} looks different from {LiftPreset.All[k].Name}");
                    }
                }

                Assert.AreSame(pictures.Find(LiftPreset.Double), pictures.Take(LiftPreset.Double, material), "taken once");
            }
            finally
            {
                pictures.Dispose();
                Object.DestroyImmediate(sun);
                Object.DestroyImmediate(material);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        [Test]
        public void Cards_FitTheScreen_BesideTheInspectionPanel()
        {
            foreach (var (w, h) in new[] { (1280f, 720f), (1440f, 900f), (1600f, 900f), (1920f, 1080f), (2560f, 1440f), (3456f, 2160f) })
            {
                var area = LiftPicker.Area(w, h);
                Assert.IsFalse(area.Overlaps(TerrainInspectionPanel.PanelArea), $"{w}×{h}: beside the panel");
                Assert.LessOrEqual(area.xMax, w, $"{w}×{h}");
                Assert.LessOrEqual(area.yMax, h, $"{w}×{h}");
                Assert.Greater(area.yMin, h * 0.55f, $"{w}×{h}: along the bottom");
                for (int i = 0; i < LiftPreset.All.Count; i++)
                {
                    var card = LiftPicker.Card(i, w, h);
                    Assert.IsTrue(area.Contains(card.min) && area.Contains(card.max - Vector2.one * 0.01f), $"{w}×{h}: card {i} in the row");
                    if (i > 0) Assert.Greater(card.xMin, LiftPicker.Card(i - 1, w, h).xMax, "side by side");
                }
            }
        }

        [Test]
        public void Cards_ShowWhileTheLiftToolIsOn_AndMarkTheChosenModel()
        {
            const float w = 1600f, h = 900f;
            var material = new Material(Shader.Find(ChairMeshFactory.ShaderName)) { enableInstancing = true };
            var holder = new GameObject("Picker test");
            var tool = holder.AddComponent<LiftPlacementTool>();
            tool.ChairMaterial = material;
            var picker = new LiftPicker();
            try
            {
                picker.Refresh(tool, true, holder.transform, w, h, Vector2.zero);
                Assert.IsNull(picker.Root, "nothing before the tool is on");
                tool.Activate();
                for (int i = 0; i < LiftPreset.All.Count; i++) picker.Refresh(tool, true, holder.transform, w, h, Vector2.zero);
                Assert.IsTrue(picker.Root.activeInHierarchy);
                var shown = picker.Root.GetComponentsInChildren<UnityEngine.UI.RawImage>();
                Assert.AreEqual(LiftPreset.All.Count, shown.Length);
                for (int i = 0; i < shown.Length; i++) Assert.AreSame(picker.Pictures.Find(LiftPreset.All[i]), shown[i].texture, LiftPreset.All[i].Name + ": its own picture");

                // Clicking in the middle of a card finds its model; between and outside the cards there is none.
                foreach (var preset in LiftPreset.All)
                {
                    int i = LiftPreset.All.ToList().IndexOf(preset);
                    Assert.AreSame(preset, LiftPicker.CardAt(LiftPicker.Card(i, w, h).center, w, h));
                    tool.Preset = preset;
                    picker.Refresh(tool, true, holder.transform, w, h, Vector2.zero);
                    var marked = picker.Root.GetComponentsInChildren<UnityEngine.UI.Image>().Where(m => m.name.StartsWith("Chosen ") && m.enabled).ToArray();
                    Assert.AreEqual("Chosen " + preset.Name, marked.Single().name);
                }

                Assert.IsNull(LiftPicker.CardAt(new Vector2(700f, 300f), w, h));
                picker.Refresh(tool, false, holder.transform, w, h, Vector2.zero);
                Assert.IsFalse(picker.Root.activeSelf, "hidden with the panel");
                tool.Deactivate();
                picker.Refresh(tool, true, holder.transform, w, h, Vector2.zero);
                Assert.IsFalse(picker.Root.activeSelf, "gone with the tool");
            }
            finally
            {
                picker.Dispose();
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void Cards_TellWhatEachLiftIsFor()
        {
            CollectionAssert.AreEqual(new[] { "Gondola", "base to summit", "8 seats · 6.0 m/s", "2,880 riders/h", "" }, LiftPicker.Lines(LiftPreset.Gondola, null));
            CollectionAssert.AreEqual(new[] { "Express six", "base to summit", "6 seats · 5.0 m/s", "3,600 riders/h", "$1,234" },
                LiftPicker.Lines(LiftPreset.ExpressSix, new LiftQuote(1_000, 200, 34, 0, 0, 0, 1, 1, 1, 0)));
            Assert.AreEqual("green runs, lower mountain", LiftPicker.Lines(LiftPreset.Double, null)[1]);
            Assert.AreEqual("mid-mountain", LiftPicker.Lines(LiftPreset.ExpressQuad, null)[1]);
        }
    }
}
