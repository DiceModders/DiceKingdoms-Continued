using System;
using System.Collections.Generic;
using DiceKingdoms.Game;
using Unity.Mathematics;
using UnityEngine;

namespace DiceKingdoms.Interface
{
	/// <summary>
	/// Lays out a tech tree: one <see cref="TechnologySlot"/> per tree slot on a grid and one
	/// <see cref="TechnologyLink"/> per slot link, then pushes learnt / learnable / demo-locked state, learning
	/// availability and stored resources into them. The original re-evaluated that state every frame; the rebuild
	/// does it in <see cref="Populate"/>, when StoredResources / LearningAvailable change, and on <see cref="Refresh"/>
	/// (the owner calls it when the island's technologies change).
	/// </summary>
	public class TechTreeInterface : MonoBehaviour
	{
		private readonly struct Element
		{
			public readonly Technology technology;

			public readonly TechnologySlot slot;

			public readonly TechnologyLink[] links;

			public Element(Technology technology, TechnologySlot slot, TechnologyLink[] links)
			{
				this.technology = technology;
				this.slot = slot;
				this.links = links;
			}
		}

		[SerializeField]
		[Header("References")]
		private TechnologySlot technologySlotPrefab;

		[SerializeField]
		private TechnologyLink technologyLinkPrefab;

		[SerializeField]
		private RectTransform slotsHolder;

		[SerializeField]
		private RectTransform linksHolder;

		[SerializeField]
		private Technologies technologies;

		[Header("Parameters")]
		[SerializeField]
		private float gridSize;

		[SerializeField]
		private float portOffset;

		[SerializeField]
		private float portSpacing;

		private readonly List<Element> elements = new List<Element>();

		// Instances kept (inactive) by Clear and reused by the next Populate (the original used Utility.Pooling).
		private readonly List<TechnologySlot> spareSlots = new List<TechnologySlot>();

		private readonly List<TechnologyLink> spareLinks = new List<TechnologyLink>();

		private readonly List<TechnologyLink> linkBuffer = new List<TechnologyLink>();

		private ResourceAmount storedResources;

		private bool learningAvailable;

		public TechTree TechTree { get; set; }

		public Func<Technology, bool> IsTechnologyLearnt { get; set; }

		public Func<Technology, bool> IsTechnologyLearnable { get; set; }

		public Func<Technology, bool> IsTechnologyDemoLocked { get; set; }

		public ResourceAmount StoredResources
		{
			get
			{
				return storedResources;
			}
			set
			{
				if (storedResources == value)
					return;
				storedResources = value;
				Refresh();
			}
		}

		public PlayerSkins PlayerSkins { get; set; }

		public PlayerColor PlayerColor { get; set; }

		public Action<Technology> OnClickTechnology { get; set; }

		public bool LearningAvailable
		{
			get
			{
				return learningAvailable;
			}
			set
			{
				if (learningAvailable == value)
					return;
				learningAvailable = value;
				Refresh();
			}
		}

		public void Clear()
		{
			for (int i = 0; i < elements.Count; i++)
			{
				Element element = elements[i];
				element.slot.Hovered = false;
				element.slot.gameObject.SetActive(false);
				spareSlots.Add(element.slot);
				for (int j = 0; j < element.links.Length; j++)
				{
					element.links[j].gameObject.SetActive(false);
					spareLinks.Add(element.links[j]);
				}
			}
			elements.Clear();
		}

		private float2 SlotPosition(TechTree.Slot slot)
		{
			return SlotPosition(slot.position);
		}

		// Centre of a grid cell.
		private float2 SlotPosition(int2 index)
		{
			return new float2((index.x + 0.5f) * gridSize, (index.y + 0.5f) * gridSize);
		}

		private float2 PortPosition(TechTree.Slot slot, int port, bool from)
		{
			return PortPosition(slot.position, from, port);
		}

		// Outgoing ports on the right of the slot, incoming on the left; port index steps vertically.
		private float2 PortPosition(int2 slotIndex, bool from, int portIndex)
		{
			float side = from ? 1f : -1f;
			return SlotPosition(slotIndex) + new float2(side * portOffset, portIndex * portSpacing);
		}

		[ContextMenu("Populate")]
		public void Populate()
		{
			Clear();
			TechTree.Slot[] slots = TechTree.Slots;
			for (int i = 0; i < slots.Length; i++)
			{
				TechTree.Slot treeSlot = slots[i];
				Technology technology = technologies.Get(treeSlot.technology);

				TechnologySlot slot = AllocateSlot();
				float2 position = SlotPosition(treeSlot);
				slot.transform.localPosition = new Vector3(position.x, position.y, 0f);
				slot.Technology = technology;
				slot.PlayerSkins = PlayerSkins;
				slot.PlayerColor = PlayerColor;
				slot.OnClick = () => OnClickTechnology?.Invoke(technology);
				slot.Init();

				linkBuffer.Clear();
				TechTree.Slot.Link[] links = treeSlot.links;
				int linkCount = links != null ? links.Length : 0;
				for (int j = 0; j < linkCount; j++)
				{
					TechTree.Slot.Link link = links[j];
					TechnologyLink linkVisual = AllocateLink();
					float2 from = PortPosition(treeSlot.position, true, link.fromPort);
					float2 to = PortPosition(slots[link.toSlot].position, false, link.toPort);
					linkVisual.SetPath(from, to);
					linkBuffer.Add(linkVisual);
				}
				elements.Add(new Element(technology, slot, linkBuffer.ToArray()));
			}
			Refresh();
		}

		/// <summary>Re-evaluates every slot's state (learnt, learnable, locked), demo lock, availability and resources.</summary>
		public void Refresh()
		{
			if (IsTechnologyLearnt == null || IsTechnologyLearnable == null || IsTechnologyDemoLocked == null)
				return;
			for (int i = 0; i < elements.Count; i++)
			{
				Element element = elements[i];
				TechnologyState state = IsTechnologyLearnt(element.technology)
					? TechnologyState.LEARNT
					: IsTechnologyLearnable(element.technology) ? TechnologyState.LEARNABLE : TechnologyState.LOCKED;
				TechnologySlot slot = element.slot;
				slot.State = state;
				slot.LearningAvailable = learningAvailable;
				slot.StoredResources = storedResources;
				slot.DemoLocked = IsTechnologyDemoLocked(element.technology);
				for (int j = 0; j < element.links.Length; j++)
					element.links[j].State = state;
			}
		}

		private TechnologySlot AllocateSlot()
		{
			int last = spareSlots.Count - 1;
			if (last < 0)
				return Instantiate(technologySlotPrefab, slotsHolder, false);
			TechnologySlot slot = spareSlots[last];
			spareSlots.RemoveAt(last);
			slot.gameObject.SetActive(true);
			return slot;
		}

		private TechnologyLink AllocateLink()
		{
			int last = spareLinks.Count - 1;
			if (last < 0)
				return Instantiate(technologyLinkPrefab, linksHolder, false);
			TechnologyLink link = spareLinks[last];
			spareLinks.RemoveAt(last);
			link.gameObject.SetActive(true);
			return link;
		}
	}
}
