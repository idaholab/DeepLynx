// src/features/upload-center/components/FloatingPanel.tsx
"use client";

import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
  type RefObject,
} from "react";
import { createPortal } from "react-dom";

interface FloatingPanelProps {
  anchorRef: RefObject<HTMLElement | null>;
  isOpen: boolean;
  onClose: () => void;
  /** Panel width in px; defaults to the anchor's width. */
  width?: number;
  /** Which anchor edge the panel lines up with. */
  align?: "left" | "right";
  children: ReactNode;
}

/**
 * Dropdown panel rendered in a portal with fixed positioning, so it is not clipped by
 * scrolling ancestors such as the Records table wrapper. Follows the anchor on scroll/resize
 * and closes on an outside click.
 */
export default function FloatingPanel({
  anchorRef,
  isOpen,
  onClose,
  width,
  align = "left",
  children,
}: FloatingPanelProps) {
  const panelRef = useRef<HTMLDivElement>(null);
  const [position, setPosition] = useState<{
    top: number;
    left: number;
    width: number;
  } | null>(null);

  useLayoutEffect(() => {
    if (!isOpen) {
      setPosition(null);
      return;
    }
    const update = () => {
      const anchor = anchorRef.current;
      if (!anchor) return;
      const rect = anchor.getBoundingClientRect();
      const panelWidth = width ?? rect.width;
      const left = align === "right" ? rect.right - panelWidth : rect.left;
      setPosition({
        top: rect.bottom + 8,
        left: Math.max(8, Math.min(left, window.innerWidth - panelWidth - 8)),
        width: panelWidth,
      });
    };
    update();
    window.addEventListener("scroll", update, true);
    window.addEventListener("resize", update);
    return () => {
      window.removeEventListener("scroll", update, true);
      window.removeEventListener("resize", update);
    };
  }, [isOpen, anchorRef, width, align]);

  useEffect(() => {
    if (!isOpen) return;
    const handleMouseDown = (e: MouseEvent) => {
      const target = e.target as Node;
      if (
        panelRef.current?.contains(target) ||
        anchorRef.current?.contains(target)
      ) {
        return;
      }
      onClose();
    };
    document.addEventListener("mousedown", handleMouseDown);
    return () => document.removeEventListener("mousedown", handleMouseDown);
  }, [isOpen, anchorRef, onClose]);

  if (!isOpen || !position) return null;

  return createPortal(
    <div
      ref={panelRef}
      className="fixed z-[100] rounded-box bg-base-100 p-4 text-base-content shadow-lg"
      style={{ top: position.top, left: position.left, width: position.width }}
    >
      {children}
    </div>,
    document.body,
  );
}
