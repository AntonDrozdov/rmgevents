import { useEffect, useId, useRef, useState } from "react";
import { createPortal } from "react-dom";
import type { GuestTagDto } from "../types";

export function GuestTableTags({ tags }: { tags: GuestTagDto[] }) {
  const row = useRef<HTMLDivElement>(null);
  const tooltipId = useId();
  const [overflow, setOverflow] = useState(false);
  const [position, setPosition] = useState<{ left: number; top: number } | null>(null);

  useEffect(() => {
    const element = row.current;
    if (!element) return;
    const measure = () => setOverflow(element.scrollWidth > element.clientWidth);
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    measure();
    return () => observer.disconnect();
  }, [tags]);

  useEffect(() => {
    if (!position) return;
    const close = () => setPosition(null);
    window.addEventListener("scroll", close, true);
    window.addEventListener("resize", close);
    return () => {
      window.removeEventListener("scroll", close, true);
      window.removeEventListener("resize", close);
    };
  }, [position]);

  const show = () => {
    if (!overflow || !row.current) return;
    const rect = row.current.getBoundingClientRect();
    const zoom = Number(getComputedStyle(document.body).zoom) || 1;
    setPosition({
      left: Math.max(8, Math.min(rect.left / zoom, window.innerWidth / zoom - 328)),
      top: (rect.top + rect.height / 2) / zoom,
    });
  };

  return <>
    <div ref={row} className="guest-tags-cell" tabIndex={overflow ? 0 : undefined}
      aria-describedby={position ? tooltipId : undefined}
      onMouseEnter={show} onMouseLeave={() => setPosition(null)}
      onFocus={show} onBlur={() => setPosition(null)}
      onKeyDown={event => { if (event.key === "Escape") setPosition(null); }}>
      {tags.map(tag => <span className="tag-badge" key={tag.id}>{tag.name}</span>)}
    </div>
    {position && createPortal(
      <div id={tooltipId} role="tooltip" className="guest-tags-tooltip" style={position}>
        {tags.map(tag => <span className="tag-badge" key={tag.id}>{tag.name}</span>)}
      </div>, document.body)}
  </>;
}
