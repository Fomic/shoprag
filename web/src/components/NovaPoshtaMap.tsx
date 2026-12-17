/// <reference types="leaflet.markercluster" />
import { useEffect, useRef } from 'react';
import * as L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import 'leaflet.markercluster';
import 'leaflet.markercluster/dist/MarkerCluster.css';
import 'leaflet.markercluster/dist/MarkerCluster.Default.css';
import type { NovaPoshtaWarehouse } from '../api/client';
import { uk } from '../i18n/uk';

const postomatTypes = new Set([
  'f9316480-5f2d-425d-bc2c-ac7cd29decf0',
  '95dc212d-479c-4ffb-a8ab-8c1b9073d0bc',
]);
const mapTileUrl = import.meta.env.VITE_MAP_TILES_URL || 'https://tile.openstreetmap.org/{z}/{x}/{y}.png';
const mapAttribution = import.meta.env.VITE_MAP_TILES_ATTRIBUTION || '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a> contributors';

export function NovaPoshtaMap({ warehouses, onSelect, selectedCityRef }: {
  warehouses: NovaPoshtaWarehouse[];
  onSelect: (warehouse: NovaPoshtaWarehouse) => void;
  selectedCityRef?: string;
}) {
  const containerRef = useRef<HTMLDivElement | null>(null);
  const mapRef = useRef<L.Map | null>(null);
  const markersRef = useRef<L.MarkerClusterGroup | null>(null);
  const viewport = useRef<{ cityRef?: string; fitted: boolean }>({ fitted: false });

  useEffect(() => {
    if (!containerRef.current) return;

    const map = L.map(containerRef.current, { scrollWheelZoom: false, zoomControl: true }).setView([48.3794, 31.1656], 6);
    L.tileLayer(mapTileUrl, { maxZoom: 19, attribution: mapAttribution }).addTo(map);
    const markers = L.markerClusterGroup({
      chunkedLoading: true,
      maxClusterRadius: 52,
      showCoverageOnHover: false,
      spiderfyOnMaxZoom: true,
      iconCreateFunction: (cluster) => {
        const count = cluster.getChildCount();
        const size = count < 10 ? 'small' : count < 100 ? 'medium' : 'large';
        return L.divIcon({
          html: `<span>${count}</span>`,
          className: `np-map-cluster np-map-cluster-${size}`,
          iconSize: L.point(42, 42),
        });
      },
    }).addTo(map);
    mapRef.current = map;
    markersRef.current = markers;
    viewport.current = { fitted: false };

    const resizeObserver = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(() => map.invalidateSize());
    resizeObserver?.observe(containerRef.current);
    const resizeTimer = window.setTimeout(() => map.invalidateSize(), 80);

    return () => {
      window.clearTimeout(resizeTimer);
      resizeObserver?.disconnect();
      map.remove();
      mapRef.current = null;
      markersRef.current = null;
    };
  }, []);

  useEffect(() => {
    const map = mapRef.current;
    const markers = markersRef.current;
    if (!map || !markers) return;

    markers.clearLayers();
    const locatedWarehouses = warehouses.filter((warehouse): warehouse is NovaPoshtaWarehouse & { latitude: number; longitude: number } =>
      (!selectedCityRef || warehouse.settlementRef?.toLowerCase() === selectedCityRef.toLowerCase())
      && typeof warehouse.latitude === 'number' && Number.isFinite(warehouse.latitude)
      && typeof warehouse.longitude === 'number' && Number.isFinite(warehouse.longitude));

    const layers = locatedWarehouses.map((warehouse) => {
      const isPostomat = postomatTypes.has(warehouse.typeOfWarehouse?.toLowerCase() ?? '');
      const marker = L.marker([warehouse.latitude, warehouse.longitude], {
        title: warehouse.name,
        alt: warehouse.name,
        icon: L.divIcon({
          className: 'np-map-marker-host',
          html: `<span class="np-map-pin ${isPostomat ? 'np-map-pin-locker' : 'np-map-pin-branch'}"><span></span></span>`,
          iconSize: [30, 38],
          iconAnchor: [15, 36],
          popupAnchor: [0, -34],
        }),
      });

      const popup = document.createElement('div');
      popup.className = 'np-map-popup';
      const name = document.createElement('p');
      name.className = 'np-map-popup-title';
      name.textContent = warehouse.name;
      popup.append(name);
      if (warehouse.cityDescription) {
        const city = document.createElement('p');
        city.className = 'np-map-popup-address';
        city.textContent = warehouse.cityDescription;
        popup.append(city);
      }
      if (warehouse.shortAddress) {
        const address = document.createElement('p');
        address.className = 'np-map-popup-address';
        address.textContent = warehouse.shortAddress;
        popup.append(address);
      }
      const chooseButton = document.createElement('button');
      chooseButton.className = 'np-map-popup-select';
      chooseButton.type = 'button';
      chooseButton.textContent = uk.checkout.mapChoosePoint;
      chooseButton.addEventListener('click', () => {
        map.closePopup();
        onSelect(warehouse);
      });
      popup.append(chooseButton);
      marker.bindPopup(popup, { autoPanPadding: [20, 20] });
      return marker;
    });

    markers.addLayers(layers);
    if (viewport.current.cityRef !== selectedCityRef) {
      viewport.current = { cityRef: selectedCityRef, fitted: false };
      if (!selectedCityRef) map.setView([48.3794, 31.1656], 6);
    }
    if (selectedCityRef && !viewport.current.fitted && locatedWarehouses.length > 0) {
      map.fitBounds(markers.getBounds(), { padding: [30, 30], maxZoom: 14 });
      viewport.current.fitted = true;
    }
    const resizeTimer = window.setTimeout(() => map.invalidateSize(), 80);
    return () => window.clearTimeout(resizeTimer);
  }, [warehouses, onSelect, selectedCityRef]);

  const locatedCount = warehouses.filter((warehouse) =>
    (!selectedCityRef || warehouse.settlementRef?.toLowerCase() === selectedCityRef.toLowerCase())
    && Number.isFinite(warehouse.latitude) && Number.isFinite(warehouse.longitude)).length;

  return <div className="space-y-2">
    <div className="overflow-hidden rounded-control border border-border-soft">
      <div ref={containerRef} className="h-72 w-full sm:h-[28rem]" role="application" aria-label={uk.checkout.mapInstructions} />
    </div>
    {warehouses.length > 0 && locatedCount === 0 ? <p className="text-sm text-muted">{uk.checkout.mapNoCoordinates}</p> : locatedCount > 0 ? <>
      <p className="text-sm text-muted" aria-live="polite">{uk.checkout.mapPointCount.replace('{count}', String(locatedCount))}</p>
      <p className="text-xs text-muted">{uk.checkout.mapInstructions}</p>
      <div className="flex flex-wrap gap-x-4 gap-y-2 text-xs text-muted" aria-label={uk.checkout.deliveryPoint}>
        <span className="inline-flex items-center gap-2"><span className="np-map-legend-dot np-map-legend-branch" aria-hidden="true" />{uk.checkout.mapBranchLegend}</span>
        <span className="inline-flex items-center gap-2"><span className="np-map-legend-dot np-map-legend-locker" aria-hidden="true" />{uk.checkout.mapLockerLegend}</span>
      </div>
    </> : null}
  </div>;
}
